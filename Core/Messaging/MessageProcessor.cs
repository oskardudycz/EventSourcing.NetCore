namespace Core.Messaging;

public static class MessageProcessor
{
    private static readonly ConcurrentDictionary<Type, Func<IServiceProvider, IMessageEnvelope, CancellationToken, Task>>
        Processors = new();

    public static Task Handle(IServiceProvider serviceProvider, IMessageEnvelope envelope, CancellationToken ct) =>
        ProcessorsOf(envelope.Message.GetType())(serviceProvider, envelope, ct);

    private static Func<IServiceProvider, IMessageEnvelope, CancellationToken, Task> ProcessorsOf(Type messageType) =>
        Processors.GetOrAdd(messageType, type =>
            typeof(MessageProcessor)
                .GetMethod(nameof(HandleWith), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(type)
                .CreateDelegate<Func<IServiceProvider, IMessageEnvelope, CancellationToken, Task>>()
        );

    private static async Task HandleWith<TMessage>(IServiceProvider provider, IMessageEnvelope envelope,
        CancellationToken ct)
        where TMessage : notnull
    {
        foreach (var handler in provider.GetServices<IEventHandler<MessageEnvelope<TMessage>>>())
            await MessageContext.Process(NameOf(handler), () => handler.Handle((MessageEnvelope<TMessage>)envelope, ct))
                .ConfigureAwait(false);

        foreach (var handler in provider.GetServices<IEventHandler<TMessage>>())
            await MessageContext.Process(NameOf(handler), () => handler.Handle((TMessage)envelope.Message, ct))
                .ConfigureAwait(false);
    }

    private static string NameOf(object handler) => NameOf(handler.GetType());

    private static string NameOf(Type type) =>
        type.IsGenericType
            ? $"{type.Name[..type.Name.IndexOf('`')]}<{string.Join(", ", type.GetGenericArguments().Select(NameOf))}>"
            : type.Name;
}
