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

        var published = 0;
        foreach (var message in leftovers)
            if (await publisher.Publish(message, null, connection, transaction, ct).ConfigureAwait(false))
                published++;

        await transaction.CommitAsync(ct).ConfigureAwait(false);

        return published;
    }

    private async Task<bool> TryLockSweep(NpgsqlConnection connection, NpgsqlTransaction transaction,
        CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(
            "select pg_try_advisory_xact_lock(hashtext($1))",
            connection,
            transaction
        );
        command.Parameters.Add(new NpgsqlParameter { Value = $"{table.Schema}.sweep" });

        return (bool)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }
}
