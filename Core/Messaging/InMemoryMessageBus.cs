namespace Core.Messaging;

public class InMemoryMessageBus(
    IServiceProvider serviceProvider,
    IEnumerable<MessageRoutes> routes,
    IEnumerable<MessageChannel> channels,
    IEnumerable<MessageQueue> queues,
    IEnumerable<MessageSubscription> subscriptions,
    InMemoryMessageBusOptions? options = null
): IMessageBus, IEventBus, ICommandBus
{
    private readonly MessageRouter router = new(routes);
    private readonly HashSet<string> channels = channels.Select(channel => channel.Name).ToHashSet();
    private readonly ILookup<string, MessageQueue> bindings = queues.ToLookup(queue => queue.Channel);
    private readonly ILookup<(string? Queue, Type MessageType), MessageSubscription> handlers =
        subscriptions.ToLookup(subscription => (subscription.Queue, subscription.MessageType));
    private readonly ILookup<Type, MessageSubscription> handlersByType =
        subscriptions.ToLookup(subscription => subscription.MessageType);

    public async Task Publish(IReadOnlyList<object> messages, CancellationToken ct)
    {
        for (var position = 0; position < messages.Count; position++)
        {
            var message = messages[position];
            var messageType = message.GetType();
            var values = MessageContext.InheritForPublished(messageType.FullName!, position);

            if (options?.DeliversByType == true)
            {
                await Deliver(message, values, handlersByType[messageType].ToList(), ct)
                    .ConfigureAwait(false);
                continue;
            }

            var route = router.DeclaredRouteFor(message, channels);

            foreach (var binding in bindings[route.Target!])
            {
                if (!RoutingPattern.Matches(binding.RoutingPattern, route.Key))
                    continue;

                await Deliver(message, values, handlers[(binding.Name, messageType)].ToList(), ct)
                    .ConfigureAwait(false);
            }
        }
    }

    public Task DeliverTo(string queue, object message, CancellationToken ct) =>
        Deliver(
            message,
            MessageContext.InheritForPublished(message.GetType().FullName!, 0),
            handlers[(queue, message.GetType())].ToList(),
            ct
        );

    private async Task Deliver(
        object message,
        MessageValues values,
        IReadOnlyList<MessageSubscription> messageHandlers,
        CancellationToken ct
    )
    {
        if (messageHandlers.Count == 0)
            return;

        using var publishing = MessageContext.Publishing(values);
        var metadata = MessageContext.Received(values.MessageId);

        await MessageContext.Handle($"handle {message.GetType().Name}", metadata, async () =>
        {
            await using var scope = serviceProvider.CreateAsyncScope();
            var envelope = MessageEnvelope.From(message, metadata);

            foreach (var handler in messageHandlers)
                await handler.Handle(scope.ServiceProvider, envelope, ct).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    Task IEventBus.Publish(IMessageEnvelope @event, CancellationToken ct) =>
        Publish([@event.Message], ct);

    Task ICommandBus.Send<TCommand>(TCommand command, CancellationToken ct) =>
        Publish([command], ct);
}
