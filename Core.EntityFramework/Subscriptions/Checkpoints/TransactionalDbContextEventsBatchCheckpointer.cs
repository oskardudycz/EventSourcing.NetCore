using Core.Events;
using Core.KurrentDB.Subscriptions;
using Core.KurrentDB.Subscriptions.Batch;
using Core.KurrentDB.Subscriptions.Checkpoints;
using Core.KurrentDB.Subscriptions.Checkpoints.Postgres;
using KurrentDB.Client;
using Microsoft.EntityFrameworkCore;
using Npgsql;

using static Core.KurrentDB.Subscriptions.Checkpoints.ISubscriptionCheckpointRepository;

namespace Core.EntityFramework.Subscriptions.Checkpoints;

public class TransactionalDbContextEventsBatchCheckpointer<TDbContext>(
    TDbContext dbContext,
    NpgsqlConnection connection,
    NpgsqlTransaction transaction,
    EventsBatchProcessor batchProcessor
): IEventsBatchCheckpointer
    where TDbContext : DbContext
{
    public async Task<StoreResult> Process(
        ResolvedEvent[] events,
        Checkpoint lastCheckpoint,
        BatchProcessingOptions options,
        CancellationToken ct
    )
    {
        await dbContext.Database.UseTransactionAsync(transaction, ct);
        var inner = new EventsBatchCheckpointer(
            new PostgresSubscriptionCheckpointRepository(connection, transaction),
            batchProcessor
        );
        var result = await inner.Process(events, lastCheckpoint, options, ct)
            .ConfigureAwait(false);

        if (result is StoreResult.Success)
        {
            await dbContext.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        else
        {
            await transaction.RollbackAsync(ct);
            return result;
        }

        return result;
    }
}
