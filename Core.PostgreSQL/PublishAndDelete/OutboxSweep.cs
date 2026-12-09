using Npgsql;

namespace Core.PostgreSQL.PublishAndDelete;

public class OutboxSweep(
    NpgsqlDataSource dataSource,
    OutboxTable table,
    OutboxPublisher publisher,
    PublishAndDeleteOutboxOptions options,
    TimeProvider clock
)
{
    public async Task<int> Sweep(CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);

        if (options.SweepLocking == SweepLocking.SingleSweep && !await TryLockSweep(connection, transaction, ct)
                .ConfigureAwait(false))
            return 0;

        var leftovers = await table.Leftovers(
            connection,
            transaction,
            clock.GetUtcNow() - options.GracePeriod,
            options.BatchSize,
            options.SweepLocking == SweepLocking.RowLocks,
            ct
        ).ConfigureAwait(false);

        var published = new List<Guid>();
        foreach (var message in leftovers)
            if (await publisher.PublishLeftover(message, connection, transaction, ct).ConfigureAwait(false))
                published.Add(message.MessageId);

        await table.Delete(connection, transaction, published, ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);

        return published.Count;
    }

    private async Task<bool> TryLockSweep(NpgsqlConnection connection, NpgsqlTransaction transaction,
        CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "select pg_try_advisory_xact_lock(hashtext(@lock_name))",
            connection,
            transaction
        );
        command.Parameters.Add(new("lock_name", $"{table.Schema}.sweep"));

        return (bool)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }
}
