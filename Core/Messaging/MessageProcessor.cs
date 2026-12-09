namespace Core.Messaging;

public static class MessageProcessor
{
    public static async Task Handle(IServiceProvider provider, IMessageEnvelope envelope, CancellationToken ct)
    {
        var messageType = envelope.Message.GetType();

        foreach (var handler in provider.GetServices<MessageHandler>()
                     .Where(handler => handler.MessageType == messageType))
            await MessageContext.Process(handler.Name, () => handler.Handle(provider, envelope, ct))
                .ConfigureAwait(false);
    }

    public static string NameOf(Type type) =>
        type.IsGenericType
            ? $"{type.Name[..type.Name.IndexOf('`')]}<{string.Join(", ", type.GetGenericArguments().Select(NameOf))}>"
            : type.Name;
}
