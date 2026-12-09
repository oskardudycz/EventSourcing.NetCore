namespace Core.Messaging;

public class InMemoryMessageBus(
    IServiceProvider serviceProvider,
    IEnumerable<MessageRoutes> routes,
    IEnumerable<MessageChannel> channels,
    IEnumerable<MessageHandler> handlers,
    InMemoryMessageBusOptions? options = null
): IMessageBus, IEventBus, ICommandBus
{
    private readonly MessageRouter router = new(routes);
    private readonly HashSet<string> channels = channels.Select(channel => channel.Name).ToHashSet();
    private readonly ILookup<Type, MessageHandler> handlers = handlers.ToLookup(handler => handler.MessageType);

    public async Task Publish(IReadOnlyList<object> messages, CancellationToken ct)
    {
        for (var position = 0; position < messages.Count; position++)
        {
            var message = messages[position];

            if (options?.ChecksRoutes != false)
                router.DeclaredRouteFor(message, channels);

            await Deliver(message, MessageContext.InheritForPublished(message.GetType().FullName!, position), ct)
                .ConfigureAwait(false);
        }
    }

    public Task Receive(object message, CancellationToken ct) =>
        Deliver(message, MessageContext.InheritForPublished(message.GetType().FullName!, 0), ct);

    private async Task Deliver(object message, MessageValues values, CancellationToken ct)
    {
        var messageHandlers = handlers[message.GetType()].ToList();
        if (messageHandlers.Count == 0)
            return;

        using var outsideOfTheTrace = MessageContext.SendsTraceContext ? null : MessageContext.OutsideOfTheTrace();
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
