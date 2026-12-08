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
    IEnumerable<MessageSubscription> subscriptions,
    ILogger<KafkaMessageBus> logger
): IMessageBus, IEventBus, ICommandBus, IHostedService, IDisposable
{
    public const string MessageId = "messageId";
    public const string TypeId = "__TypeId__";
    public const string DeliveryAttempt = "kafka_deliveryAttempt";
    public const string ExceptionType = "kafka_dlt-exception-fqcn";
    public const string ExceptionMessage = "kafka_dlt-exception-message";
    public const string DeadLettered = DeadLetterCount.Name;

    private static readonly TraceContextPropagator TraceContext = new();
    private static readonly string[] TraceContextHeaders = ["traceparent", "tracestate"];

    private readonly MessageRouter router = new(routes);
    private readonly KafkaVersionedMessageConverter converter = new(serializer);
    private readonly IReadOnlyList<MessageChannel> channels = channels.ToList();
    private readonly ILookup<(string? Queue, Type MessageType), MessageSubscription> handlers =
        subscriptions.ToLookup(subscription => (subscription.Queue, subscription.MessageType));

    private readonly CancellationTokenSource stopping = new();
    private List<Task> consumers = [];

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

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var ownChannels = channels.Where(channel => !channel.OwnedByAnotherModule).Select(channel => channel.Name);
        var deadLetterTopics = groups.Queues.Select(queue => DeadLetterTopicOf(queue.Name));
        await KafkaTopics.Declare(producer.Handle, ownChannels.Concat(deadLetterTopics)).ConfigureAwait(false);

        CheckChannelsOfOtherModulesExist();

        var queueConsumers = serviceProvider.GetServices<IConsumer<string, byte[]>>().ToList();
        consumers = groups.Queues
            .Select((queue, index) => Task.Run(() => Consume(queue, queueConsumers[index], stopping.Token),
                CancellationToken.None))
            .ToList();
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await stopping.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(consumers).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Dispose() => stopping.Dispose();

    private void CheckChannelsOfOtherModulesExist()
    {
        var others = channels.Where(channel => channel.OwnedByAnotherModule).Select(channel => channel.Name).ToList();
        if (others.Count == 0)
            return;

        using var admin = new DependentAdminClientBuilder(producer.Handle).Build();
        var topics = admin.GetMetadata(options.PublishTimeout).Topics
            .Where(topic => topic.Error.Code == ErrorCode.NoError)
            .Select(topic => topic.Topic)
            .ToHashSet();

        foreach (var channel in others.Where(channel => !topics.Contains(channel)))
            throw new InvalidOperationException(
                $"Channel '{channel}' of another module has no topic in Kafka; it is not created here");
    }

    private async Task Consume(MessageQueue queue, IConsumer<string, byte[]> consumer, CancellationToken ct)
    {
        consumer.Subscribe(queue.Channel);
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
                    logger.LogError(exception, "Consumer group '{Group}' failed to read topic '{Topic}'", queue.Name,
                        queue.Channel);
                    continue;
                }

                await Handle(queue, record, ct).ConfigureAwait(false);
                await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
                try
                {
                    consumer.Commit(record);
                }
                catch (KafkaException exception)
                {
                    logger.LogError(exception,
                        "Consumer group '{Group}' failed to commit offset {Offset} of topic '{Topic}'", queue.Name,
                        record.TopicPartitionOffset, queue.Channel);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Consumer group '{Group}' stopped reading topic '{Topic}'", queue.Name,
                queue.Channel);
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task Handle(MessageQueue queue, ConsumeResult<string, byte[]> record, CancellationToken ct)
    {
        if (!RoutingPattern.Matches(queue.RoutingPattern, record.Message.Key))
            return;

        var typeName = Header(record.Message.Headers, TypeId);
        object message;
        try
        {
            message = converter.Read(typeName, record.Message.Value);
        }
        catch (UnreadableMessageException unreadable)
        {
            await DeadLetter(queue, record, typeName, unreadable, 1, ct).ConfigureAwait(false);
            return;
        }

        var queueHandlers = handlers[(queue.Name, message.GetType())].ToList();
        if (queueHandlers.Count == 0)
            return;

        var metadata = MetadataOf(record);
        var attempts = 0;
        try
        {
            await RetryOf(typeName!, message).ExecuteAsync(async token =>
            {
                attempts++;
                await HandleOnce(message, metadata, queueHandlers, token).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (!ct.IsCancellationRequested)
        {
            await DeadLetter(queue, record, typeName, failure, attempts, ct).ConfigureAwait(false);
        }
    }

    private Task HandleOnce(
        object message,
        MessageMetadata metadata,
        IReadOnlyList<MessageSubscription> queueHandlers,
        CancellationToken ct
    ) =>
        MessageContext.Handle($"handle {message.GetType().Name}", metadata, async () =>
        {
            await using var scope = serviceProvider.CreateAsyncScope();
            var envelope = MessageEnvelope.From(message, metadata);

            foreach (var handler in queueHandlers)
                await handler.Handle(scope.ServiceProvider, envelope, ct).ConfigureAwait(false);
        });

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
        MessageQueue queue,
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

        var deadLetterTopic = DeadLetterTopicOf(queue.Name);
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

        DeadLetterCount.Add(serializer, typeName, queue.Name);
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

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(options.PublishTimeout);

        await producer.ProduceAsync(topic, new Message<string, byte[]> { Key = key!, Value = body, Headers = headers },
            timeout.Token).ConfigureAwait(false);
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

    public static string DeadLetterTopicOf(string queue) => $"{queue}-dlt";

    private static string? Header(Headers? headers, string name) =>
        headers != null && headers.TryGetLastBytes(name, out var value) ? Encoding.UTF8.GetString(value) : null;
}
