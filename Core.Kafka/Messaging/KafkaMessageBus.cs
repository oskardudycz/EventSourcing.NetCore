using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using Core.Commands;
using Core.Events;
using Core.Messaging;
using Core.OpenTelemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Context.Propagation;
using Polly;
using Polly.Retry;
using MessageMetadata = Core.Events.MessageMetadata;

namespace Core.Kafka.Messaging;

public sealed class KafkaMessageBus(
    IServiceProvider serviceProvider,
    KafkaMessageBusOptions options,
    MessageSerializer serializer,
    IProducer<string, byte[]> producer,
    KafkaConsumerGroups groups,
    IEnumerable<MessageRoutes> routes,
    IEnumerable<MessageChannel> channels,
    IEnumerable<MessageHandler> handlers,
    ILogger<KafkaMessageBus> logger
): IMessageBus, IEventBus, ICommandBus, IConsumersPerQueue, IHostedService, IDisposable
{
    public const string MessageId = "messageId";
    public const string TypeId = "__TypeId__";
    public const string DeliveryAttempt = "kafka_deliveryAttempt";
    public const string ExceptionType = "kafka_dlt-exception-fqcn";
    public const string ExceptionMessage = "kafka_dlt-exception-message";
    public const string DeadLettered = DeadLetterCount.Name;

    private static readonly TimeSpan RebalanceTimeout = TimeSpan.FromSeconds(30);
    private static readonly TraceContextPropagator TraceContext = new();
    private static readonly string[] TraceContextHeaders = ["traceparent", "tracestate"];

    private readonly MessageRouter router = new(routes);
    private readonly KafkaVersionedMessageConverter converter = new(serializer);
    private readonly IReadOnlyList<MessageChannel> channels = channels.ToList();
    private readonly ILookup<Type, MessageHandler> handlers = handlers.ToLookup(handler => handler.MessageType);

    private readonly CancellationTokenSource stopping = new();
    private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task starting = Task.CompletedTask;
    private readonly SemaphoreSlim switchingConsumers = new(1, 1);
    private List<Lane> lanes = [];
    private List<Lane> secondLanes = [];

    public Task WaitUntilStarted(CancellationToken ct) => started.Task.WaitAsync(ct);

    public int ConsumersPerQueue { get; private set; } = 1;

    public async Task SwitchConsumersPerQueue(int count, CancellationToken ct)
    {
        if (count is < 1 or > 2)
            throw new ArgumentOutOfRangeException(nameof(count), count, "The bus runs one or two consumers per queue");

        await switchingConsumers.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (count == 2)
            {
                if (secondLanes.All(lane => lane.Parked))
                {
                    secondLanes = groups.All.Zip(serviceProvider.GetServices<IConsumer<string, byte[]>>())
                        .Select(pair => new Lane(pair.First, pair.Second))
                        .ToList();
                    foreach (var lane in secondLanes)
                        Start(lane);
                }
            }
            else
                foreach (var lane in secondLanes.Where(lane => !lane.Parked))
                    await Park(lane).ConfigureAwait(false);

            ConsumersPerQueue = count;
            await EachConsumerHasPartitions(ct).ConfigureAwait(false);
        }
        finally
        {
            switchingConsumers.Release();
        }
    }

    public async Task Publish(IReadOnlyList<object> messages, CancellationToken ct)
    {
        var declared = channels.Select(channel => channel.Name).ToHashSet();
        var prepared = messages.Select((message, position) =>
        {
            var typeName = serializer.TypeNameOf(message.GetType());
            var values = MessageContext.InheritForPublished(typeName, position);
            var route = router.DeclaredRouteFor(message, declared);

            return (Route: route, Values: values, Headers: HeadersOf(typeName, values), Body: serializer.Write(message));
        }).ToList();

        foreach (var (route, values, headers, body) in prepared)
        {
            using var publishing = MessageContext.Publishing(values);
            await Send(route.Target!, route.Key, headers, body, Activity.Current?.Context ?? default, ct)
                .ConfigureAwait(false);
        }
    }

    Task IEventBus.Publish(IMessageEnvelope @event, CancellationToken ct) =>
        Publish([@event.Message], ct);

    Task ICommandBus.Send<TCommand>(TCommand command, CancellationToken ct) =>
        Publish([command], ct);

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var groupConsumers = serviceProvider.GetServices<IConsumer<string, byte[]>>().ToList();
        starting = Task.Run(() => Connect(groupConsumers, stopping.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await stopping.CancelAsync().ConfigureAwait(false);
        await starting.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await Task.WhenAll(lanes.Concat(secondLanes).Select(lane => lane.Loop)).WaitAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public void Dispose()
    {
        stopping.Dispose();
        switchingConsumers.Dispose();
    }

    private sealed class Lane(KafkaConsumerGroup group, IConsumer<string, byte[]> consumer)
    {
        public KafkaConsumerGroup Group { get; } = group;
        public IConsumer<string, byte[]> Consumer { get; } = consumer;
        public CancellationTokenSource? Running { get; set; }
        public Task Loop { get; set; } = Task.CompletedTask;
        public bool Parked => Running is null;
    }

    private void Start(Lane lane)
    {
        var running = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
        lane.Running = running;
        lane.Loop = Task.Run(() => Consume(lane.Group, lane.Consumer, running.Token), CancellationToken.None);
    }

    private async Task Park(Lane lane)
    {
        var running = lane.Running!;
        await running.CancelAsync().ConfigureAwait(false);
        await lane.Loop.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        running.Dispose();
        lane.Running = null;
    }

    private async Task EachConsumerHasPartitions(CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + RebalanceTimeout;
        while (lanes.Concat(secondLanes).Any(lane => !lane.Parked && lane.Consumer.Assignment.Count == 0))
        {
            if (DateTimeOffset.UtcNow > deadline)
                throw new TimeoutException(
                    $"Kafka message bus did not get partitions for {ConsumersPerQueue} consumers per queue within {RebalanceTimeout}");
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct).ConfigureAwait(false);
        }
    }

    private async Task Connect(List<IConsumer<string, byte[]>> groupConsumers, CancellationToken ct)
    {
        var ownChannels = channels.Where(channel => !channel.OwnedByAnotherModule).Select(channel => channel.Name);
        var deadLetterTopics = groups.All.Select(group => DeadLetterTopicOf(group.Name));
        var topics = ownChannels.Concat(deadLetterTopics).ToList();

        while (true)
        {
            try
            {
                await KafkaTopics.Declare(producer.Handle, topics, options.PublishTimeout).ConfigureAwait(false);
                break;
            }
            catch (Exception failure) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(failure, "Kafka message bus could not create its topics; retrying in {Delay}",
                    options.RetryInitialInterval);
                await Task.Delay(options.RetryInitialInterval, ct).ConfigureAwait(false);
            }
        }

        lanes = groups.All.Select((group, index) => new Lane(group, groupConsumers[index])).ToList();
        foreach (var lane in lanes)
            Start(lane);
        started.TrySetResult();
    }

    private async Task Consume(KafkaConsumerGroup group, IConsumer<string, byte[]> consumer, CancellationToken ct)
    {
        consumer.Subscribe(group.Topic);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                ConsumeResult<string, byte[]> record;
                try
                {
                    record = consumer.Consume(ct);
                }
                catch (ConsumeException exception)
                {
                    logger.LogError(exception, "Consumer group '{Group}' failed to read topic '{Topic}'", group.Name,
                        group.Topic);
                    continue;
                }

                await Handle(group, record, ct).ConfigureAwait(false);
                await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
                try
                {
                    consumer.Commit(record);
                }
                catch (KafkaException exception)
                {
                    logger.LogError(exception,
                        "Consumer group '{Group}' failed to commit offset {Offset} of topic '{Topic}'", group.Name,
                        record.TopicPartitionOffset, group.Topic);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Consumer group '{Group}' stopped reading topic '{Topic}'", group.Name,
                group.Topic);
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task Handle(KafkaConsumerGroup group, ConsumeResult<string, byte[]> record, CancellationToken ct)
    {
        if (!RoutingPattern.Matches(group.Keys, record.Message.Key))
            return;

        var typeName = Header(record.Message.Headers, TypeId);
        object message;
        try
        {
            message = converter.Read(typeName, record.Message.Value);
        }
        catch (UnreadableMessageException unreadable)
        {
            await DeadLetter(group, record, typeName, unreadable, 1, ct).ConfigureAwait(false);
            return;
        }

        var messageHandlers = handlers[message.GetType()].ToList();
        if (messageHandlers.Count == 0)
            return;

        var metadata = MetadataOf(record);
        var attempts = 0;
        try
        {
            await RetryOf(typeName!, message).ExecuteAsync(async token =>
            {
                attempts++;
                await HandleOnce(group.Name, message, metadata, messageHandlers, token).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (!ct.IsCancellationRequested)
        {
            await DeadLetter(group, record, typeName, failure, attempts, ct).ConfigureAwait(false);
        }
    }

    private async Task HandleOnce(
        string queue,
        object message,
        MessageMetadata metadata,
        IReadOnlyList<MessageHandler> messageHandlers,
        CancellationToken ct
    )
    {
        using var outsideOfTheTrace = MessageContext.OutsideOfTheTrace();

        await MessageContext.Handle($"handle {message.GetType().Name}", metadata, async () =>
        {
            await using var scope = serviceProvider.CreateAsyncScope();
            var envelope = MessageEnvelope.From(message, metadata);

            foreach (var handler in messageHandlers)
                await handler.Handle(scope.ServiceProvider, envelope, ct).ConfigureAwait(false);
        }, queue).ConfigureAwait(false);
    }

    private ResiliencePipeline RetryOf(string typeName, object message)
    {
        var retry = RetryBackOff.Exponential(options.RetryInitialInterval);
        retry.ShouldHandle = new PredicateBuilder().Handle<Exception>(failure =>
            failure is not OperationCanceledException
            && MessageFailureStrategy.RetryUnlessUnreadable(typeName, message, failure)
            == MessageFailureStrategy.Decision.Retry);

        return new ResiliencePipelineBuilder().AddRetry(retry).Build();
    }

    private async Task DeadLetter(
        KafkaConsumerGroup group,
        ConsumeResult<string, byte[]> record,
        string? typeName,
        Exception failure,
        int attempts,
        CancellationToken ct
    )
    {
        var headers = new Headers();
        foreach (var header in record.Message.Headers.Where(header => !TraceContextHeaders.Contains(header.Key)))
            headers.Add(header.Key, header.GetValueBytes());
        var attempt = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(attempt, attempts);
        headers.Add(DeliveryAttempt, attempt);
        headers.Add(ExceptionType, Encoding.UTF8.GetBytes(failure.GetType().FullName!));
        headers.Add(ExceptionMessage, Encoding.UTF8.GetBytes(failure.Message));

        var deadLetterTopic = DeadLetterTopicOf(group.Name);
        var created = TraceContextOf(record.Message.Headers).ActivityContext;
        var sending = new RetryStrategyOptions
        {
            MaxRetryAttempts = int.MaxValue,
            Delay = options.RetryInitialInterval,
            ShouldHandle = new PredicateBuilder().Handle<Exception>(error => error is not OperationCanceledException)
        };

        await new ResiliencePipelineBuilder().AddRetry(sending).Build().ExecuteAsync(token =>
                new ValueTask(Send(deadLetterTopic, record.Message.Key, headers, record.Message.Value, created, token)),
            ct).ConfigureAwait(false);

        DeadLetterCount.Add(serializer, typeName, group.Name);
        logger.LogError(failure, "Message of type {Type} moved to {DeadLetterTopic} after {Attempts} attempts",
            typeName, deadLetterTopic, attempts);
    }

    private async Task Send(
        string topic,
        string? key,
        Headers headers,
        byte[] body,
        ActivityContext parent,
        CancellationToken ct
    )
    {
        using var activity = ActivitySourceProvider.Instance.StartActivity($"send {topic}", ActivityKind.Producer,
            parent);
        activity?.SetTag("messaging.system", "kafka");
        activity?.SetTag("messaging.destination.name", topic);

        var context = activity?.Context ?? parent;
        if (context != default && MessageContext.SendsTraceContext)
            TraceContext.Inject(new PropagationContext(context, default), headers, (carrier, name, value) =>
            {
                carrier.Remove(name);
                carrier.Add(name, Encoding.UTF8.GetBytes(value));
            });

        await MessagingMetrics.Sending(topic, () => Produce(topic, key, headers, body, ct)).ConfigureAwait(false);
    }

    private async Task Produce(string topic, string? key, Headers headers, byte[] body, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(options.PublishTimeout);

        try
        {
            await WaitUntilStarted(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"Kafka message bus has not connected within {options.PublishTimeout}; the message to channel '{topic}' was not sent");
        }

        try
        {
            await producer.ProduceAsync(topic,
                new Message<string, byte[]> { Key = key!, Value = body, Headers = headers },
                timeout.Token).ConfigureAwait(false);
        }
        catch (ProduceException<string, byte[]> failure)
        {
            throw new InvalidOperationException(
                $"Kafka did not take the message to channel '{topic}': {failure.Error.Reason}", failure);
        }
    }

    private static MessageMetadata MetadataOf(ConsumeResult<string, byte[]> record)
    {
        var headers = record.Message.Headers;
        var traceContext = TraceContextOf(headers);
        var correlationId = Header(headers, MessageContext.CorrelationId) ?? Guid.CreateVersion7().ToString();

        return new MessageMetadata(
            Header(headers, MessageId) ?? Guid.CreateVersion7().ToString(),
            correlationId,
            Header(headers, MessageContext.CausationId) ?? correlationId,
            Header(headers, MessageContext.CustomerId),
            traceContext.ActivityContext != default ? traceContext : null
        );
    }

    private static PropagationContext TraceContextOf(Headers headers) =>
        TraceContext.Extract(default, headers,
            (carrier, name) => Header(carrier, name) is { } value ? [value] : []);

    private static Headers HeadersOf(string typeName, MessageValues values)
    {
        var headers = new Headers
        {
            { TypeId, Encoding.UTF8.GetBytes(typeName) },
            { MessageId, Encoding.UTF8.GetBytes(values.MessageId) },
            { MessageContext.CorrelationId, Encoding.UTF8.GetBytes(values.CorrelationId) },
            { MessageContext.CausationId, Encoding.UTF8.GetBytes(values.CausationId) }
        };
        if (values.CustomerId != null)
            headers.Add(MessageContext.CustomerId, Encoding.UTF8.GetBytes(values.CustomerId));

        return headers;
    }

    public static string DeadLetterTopicOf(string group) => $"{group}-dlt";

    private static string? Header(Headers? headers, string name) =>
        headers != null && headers.TryGetLastBytes(name, out var value) ? Encoding.UTF8.GetString(value) : null;
}
