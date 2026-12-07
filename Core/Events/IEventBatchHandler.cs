namespace Core.Events;

public interface IEventBatchHandler
{
    Task Handle(IMessageEnvelope[] eventInEnvelopes, CancellationToken ct);
}
