namespace Core.Events;

public interface IEventBatchHandler
{
    public Task Handle(IEventEnvelope[] eventInEnvelopes, CancellationToken ct);
}
