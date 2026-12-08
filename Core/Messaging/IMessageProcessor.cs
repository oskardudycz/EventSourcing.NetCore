namespace Core.Messaging;

public interface IMessageProcessor
{
    string Kind => "processor";

    string Name => MessageProcessor.NameOf(GetType());

    bool CanHandle(Type messageType);

    Task Handle(IMessageEnvelope[] messages, CancellationToken ct);
}
