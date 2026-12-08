namespace Core.Messaging;

public record MessageSubscription(
    string? Queue,
    Type MessageType,
    string Name,
    Func<IServiceProvider, IMessageEnvelope, CancellationToken, Task> Handle
)
{
    public static MessageSubscription Of<THandled>(
        string? queue,
        string name,
        Func<IServiceProvider, THandled, CancellationToken, Task> handle
    ) where THandled : notnull =>
        typeof(THandled).IsGenericType && typeof(THandled).GetGenericTypeDefinition() == typeof(MessageEnvelope<>)
            ? new MessageSubscription(queue, typeof(THandled).GetGenericArguments()[0], name,
                (provider, envelope, ct) => handle(provider, (THandled)envelope, ct))
            : new MessageSubscription(queue, typeof(THandled), name,
                (provider, envelope, ct) => handle(provider, (THandled)envelope.Message, ct));
}
