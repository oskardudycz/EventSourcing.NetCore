namespace Core.Messaging;

public record MessageHandler(
    Type MessageType,
    string Name,
    Func<IServiceProvider, IMessageEnvelope, CancellationToken, Task> Handle
)
{
    public static MessageHandler Of<THandled>(
        string name,
        Func<IServiceProvider, THandled, CancellationToken, Task> handle
    ) where THandled : notnull =>
        typeof(THandled).IsGenericType && typeof(THandled).GetGenericTypeDefinition() == typeof(MessageEnvelope<>)
            ? new MessageHandler(typeof(THandled).GetGenericArguments()[0], name,
                (provider, envelope, ct) => handle(provider, (THandled)envelope, ct))
            : new MessageHandler(typeof(THandled), name,
                (provider, envelope, ct) => handle(provider, (THandled)envelope.Message, ct));
}
