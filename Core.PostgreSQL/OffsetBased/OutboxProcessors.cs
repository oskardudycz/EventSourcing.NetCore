namespace Core.PostgreSQL.OffsetBased;

public class OutboxProcessors(ProcessorsTable processors, OffsetBasedConsumer consumer)
{
    public Task Reset(string processor, long? toGlobalPosition = null, CancellationToken ct = default) =>
        processors.Reset(processor, toGlobalPosition, ct);

    public Task CaughtUp(CancellationToken ct = default) =>
        consumer.CaughtUp(ct);
}
