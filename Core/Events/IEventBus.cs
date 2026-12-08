namespace Core.Events;

public interface IEventBus
{
    Task Publish(IMessageEnvelope @event, CancellationToken ct);
}

