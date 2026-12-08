using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using Core.Commands;
using Core.Events;
using Core.Messaging;
using Core.OpenTelemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Context.Propagation;
using Polly;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace Core.RabbitMQ.Messaging;

public sealed class RabbitMQMessageBus(
    IServiceProvider serviceProvider,
    RabbitMQConnection connection,
    RabbitMQMessageBusOptions options,
    MessageSerializer serializer,
    IEnumerable<MessageRoutes> routes,
    IEnumerable<MessageChannel> channels,
    IEnumerable<MessageQueue> queues,
    IEnumerable<MessageSubscription> subscriptions,
    ILogger<RabbitMQMessageBus> logger
): IMessageBus, IEventBus, ICommandBus, IHostedService, IDisposable
{
    public const string TypeId = "__TypeId__";
    public const string DeadLettered = DeadLetterCount.Name;

    private const ushort Prefetch = 250;
    private static readonly TraceContextPropagator TraceContext = new();
    private static readonly string[] MandatoryChannelSuffixes = ["-requests", "-internal"];

    private readonly MessageRouter router = new(routes);
    private readonly RabbitMQVersionedMessageConverter converter = new(serializer);
    private readonly IReadOnlyList<MessageChannel> channels = channels.ToList();
    private readonly IReadOnlyList<MessageQueue> queues = queues.ToList();
    private readonly ILookup<(string? Queue, Type MessageType), MessageSubscription> handlers =
        subscriptions.ToLookup(subscription => (subscription.Queue, subscription.MessageType));

    private readonly CancellationTokenSource stopping = new();
    private readonly SemaphoreSlim publishing = new(1, 1);
    private readonly ConcurrentDictionary<Task, byte> handling = new();
    private readonly List<(IChannel Channel, string Tag)> consumers = [];
    private IChannel? publisher;

    public async Task Publish(IReadOnlyList<object> messages, CancellationToken ct)
    {
        var declared = channels.Select(channel => channel.Name).ToHashSet();
        var prepared = messages.Select((message, position) =>
        {
            var typeName = serializer.TypeNameOf(message.GetType());
            var values = MessageContext.InheritForPublished(typeName, position);
            var route = router.DeclaredRouteFor(message, declared);

            return (Route: route, Values: values, TypeName: typeName, Body: serializer.Write(message));
        }).ToList();

        foreach (var (route, values, typeName, body) in prepared)
        {
            using var published = MessageContext.Publishing(values);
            await Send(route.Target!, route.Key, PropertiesOf(typeName, values), body, ct).ConfigureAwait(false);
        }
    }

    Task IEventBus.Publish(IMessageEnvelope @event, CancellationToken ct) =>
        Publish([@event.Message], ct);

    Task ICommandBus.Send<TCommand>(TCommand command, CancellationToken ct) =>
        Publish([command], ct);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await connection.Open(cancellationToken).ConfigureAwait(false);
        var amqp = serviceProvider.GetRequiredService<IConnection>();

        await using (var admin = await amqp.CreateChannelAsync(cancellationToken: cancellationToken)
                         .ConfigureAwait(false))
        {
            foreach (var channel in channels.Where(channel => !channel.OwnedByAnotherModule))
                await DeclareExchange(admin, channel.Name, cancellationToken).ConfigureAwait(false);
            foreach (var queue in queues)
                await Declare(admin, queue, cancellationToken).ConfigureAwait(false);
        }

        await CheckChannelsOfOtherModulesExist(amqp, cancellationToken).ConfigureAwait(false);

        foreach (var queue in handlers.Select(handler => handler.Key.Queue).OfType<string>().Distinct())
            consumers.Add(await Consume(amqp, queue, cancellationToken).ConfigureAwait(false));
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await stopping.CancelAsync().ConfigureAwait(false);
        foreach (var (channel, tag) in consumers.Where(consumer => consumer.Channel.IsOpen))
            await channel.BasicCancelAsync(tag, cancellationToken: cancellationToken).ConfigureAwait(false);
        await Task.WhenAll(handling.Keys).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        stopping.Dispose();
        publishing.Dispose();
    }

    private static async Task Declare(IChannel admin, MessageQueue queue, CancellationToken ct)
    {
        await DeclareExchange(admin, queue.Channel, ct).ConfigureAwait(false);

        var deadLetterExchange = DeadLetterExchangeOf(queue.Name);
        var deadLetterQueue = DeadLetterQueueOf(queue.Name);
        await admin.ExchangeDeclareAsync(deadLetterExchange, ExchangeType.Direct, durable: true, autoDelete: false,
            cancellationToken: ct).ConfigureAwait(false);
        await admin.QueueDeclareAsync(deadLetterQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" },
            cancellationToken: ct).ConfigureAwait(false);
        await admin.QueueBindAsync(deadLetterQueue, deadLetterExchange, queue.Name, cancellationToken: ct)
            .ConfigureAwait(false);

        await admin.QueueDeclareAsync(queue.Name, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-dead-letter-exchange"] = deadLetterExchange,
                ["x-dead-letter-routing-key"] = queue.Name,
                ["x-dead-letter-strategy"] = "at-least-once",
                ["x-overflow"] = "reject-publish"
            },
            cancellationToken: ct).ConfigureAwait(false);
        await admin.QueueBindAsync(queue.Name, queue.Channel, queue.RoutingPattern, cancellationToken: ct)
            .ConfigureAwait(false);
    }

    private static Task DeclareExchange(IChannel admin, string name, CancellationToken ct) =>
        admin.ExchangeDeclareAsync(name, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);

    private async Task CheckChannelsOfOtherModulesExist(IConnection amqp, CancellationToken ct)
    {
        foreach (var channel in channels.Where(channel => channel.OwnedByAnotherModule))
        {
            await using var check = await amqp.CreateChannelAsync(cancellationToken: ct).ConfigureAwait(false);
            try
            {
                await check.ExchangeDeclarePassiveAsync(channel.Name, ct).ConfigureAwait(false);
            }
            catch (OperationInterruptedException missing)
            {
                throw new InvalidOperationException(
                    $"Channel '{channel.Name}' of another module has no exchange in RabbitMQ; it is not created here",
                    missing);
            }
        }
    }

    private async Task<(IChannel Channel, string Tag)> Consume(IConnection amqp, string queue, CancellationToken ct)
    {
        var channel = await amqp.CreateChannelAsync(cancellationToken: ct).ConfigureAwait(false);
        await channel.BasicQosAsync(0, Prefetch, false, ct).ConfigureAwait(false);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            var handled = Handle(channel, queue, delivery, stopping.Token);
            handling.TryAdd(handled, 0);
            try
            {
                await handled.ConfigureAwait(false);
            }
            finally
            {
                handling.TryRemove(handled, out var _);
            }
        };

        var tag = await channel.BasicConsumeAsync(queue, autoAck: false, consumer, ct).ConfigureAwait(false);
        return (channel, tag);
    }

    private async Task Handle(IChannel channel, string queue, BasicDeliverEventArgs delivery, CancellationToken ct)
    {
        var headers = delivery.BasicProperties.Headers;
        var typeName = Header(headers, TypeId);
        object message;
        try
        {
            message = converter.Read(typeName, delivery.Body.ToArray());
        }
        catch (UnreadableMessageException unreadable)
        {
            await DeadLetter(channel, queue, delivery, typeName, unreadable, 1).ConfigureAwait(false);
            return;
        }

        var queueHandlers = handlers[(queue, message.GetType())].ToList();
        if (queueHandlers.Count == 0)
        {
            await channel.BasicAckAsync(delivery.DeliveryTag, false, CancellationToken.None).ConfigureAwait(false);
            return;
        }

        var metadata = MetadataOf(delivery);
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
            await DeadLetter(channel, queue, delivery, typeName, failure, attempts).ConfigureAwait(false);
            return;
        }

        await channel.BasicAckAsync(delivery.DeliveryTag, false, CancellationToken.None).ConfigureAwait(false);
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
        IChannel channel,
        string queue,
        BasicDeliverEventArgs delivery,
        string? typeName,
        Exception failure,
        int attempts
    )
    {
        DeadLetterCount.Add(serializer, typeName, queue);
        await channel.BasicRejectAsync(delivery.DeliveryTag, requeue: false, CancellationToken.None)
            .ConfigureAwait(false);
        logger.LogError(failure, "Message of type {Type} moved to {DeadLetterQueue} after {Attempts} attempts",
            typeName, DeadLetterQueueOf(queue), attempts);
    }

    private async Task Send(string exchange, string? key, BasicProperties properties, byte[] body, CancellationToken ct)
    {
        using var activity = ActivitySourceProvider.Instance.StartActivity($"send {exchange}", ActivityKind.Producer);
        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", exchange);

        if (Activity.Current?.Context is { } context && context != default && MessageContext.SendsTraceContext)
            TraceContext.Inject(new PropagationContext(context, default), properties.Headers!,
                (carrier, name, value) => carrier[name] = value);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(options.PublishTimeout);

        await publishing.WaitAsync(timeout.Token).ConfigureAwait(false);
        try
        {
            if (publisher is not { IsOpen: true })
                publisher = await serviceProvider.GetRequiredService<IConnection>().CreateChannelAsync(
                    new CreateChannelOptions(publisherConfirmationsEnabled: true,
                        publisherConfirmationTrackingEnabled: true),
                    timeout.Token).ConfigureAwait(false);

            await publisher.BasicPublishAsync(exchange, key ?? "", IsMandatory(exchange), properties, body,
                timeout.Token).ConfigureAwait(false);
        }
        catch (PublishReturnException returned)
        {
            throw new InvalidOperationException(
                $"RabbitMQ could not route the message to channel '{exchange}': {returned.ReplyText}", returned);
        }
        finally
        {
            publishing.Release();
        }
    }

    private static BasicProperties PropertiesOf(string typeName, MessageValues values)
    {
        var headers = new Dictionary<string, object?>
        {
            [TypeId] = typeName,
            [MessageContext.CorrelationId] = values.CorrelationId,
            [MessageContext.CausationId] = values.CausationId
        };
        if (values.CustomerId != null)
            headers[MessageContext.CustomerId] = values.CustomerId;

        return new BasicProperties
        {
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            MessageId = values.MessageId,
            Headers = headers
        };
    }

    private static MessageMetadata MetadataOf(BasicDeliverEventArgs delivery)
    {
        var headers = delivery.BasicProperties.Headers;
        var traceContext = TraceContext.Extract(default, headers,
            (carrier, name) => Header(carrier, name) is { } value ? [value] : []);
        var correlationId = Header(headers, MessageContext.CorrelationId) ?? Guid.CreateVersion7().ToString();

        return new MessageMetadata(
            delivery.BasicProperties.MessageId ?? Guid.CreateVersion7().ToString(),
            correlationId,
            Header(headers, MessageContext.CausationId) ?? correlationId,
            Header(headers, MessageContext.CustomerId),
            traceContext.ActivityContext != default ? traceContext : null
        );
    }

    private static bool IsMandatory(string channel) =>
        MandatoryChannelSuffixes.Any(channel.EndsWith);

    public static string DeadLetterExchangeOf(string queue) => $"{queue}-dlx";

    public static string DeadLetterQueueOf(string queue) => $"{queue}-dlq";

    private static string? Header(IDictionary<string, object?>? headers, string name) =>
        headers != null && headers.TryGetValue(name, out var value)
            ? value switch
            {
                byte[] bytes => Encoding.UTF8.GetString(bytes),
                string text => text,
                _ => null
            }
            : null;
}
