namespace Core.Messaging;

public interface IMessageBus
{
    Task Publish(IReadOnlyList<object> messages, CancellationToken ct);
}
