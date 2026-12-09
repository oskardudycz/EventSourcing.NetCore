using Npgsql;

namespace Core.PostgreSQL.OffsetBased;

public class OutboxProcessors(NpgsqlDataSource dataSource, ProcessorsTable processors, OffsetBasedConsumer consumer)
{
    public Task Reset(string processor, long? toGlobalPosition = null, CancellationToken ct = default) =>
        processors.Reset(dataSource, processor, toGlobalPosition, ct);

    public Task CaughtUp(CancellationToken ct = default) =>
        consumer.CaughtUp(ct);
}
