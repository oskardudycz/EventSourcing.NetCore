using System.Data.Common;
using Core.PostgreSQL;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.EntityFramework.Outbox;

public class OutboxInterceptor(PostgreSQLOutbox outbox): ISaveChangesInterceptor, IDbTransactionInterceptor
{
    private IDbContextTransaction? outboxTransaction;

    public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result) =>
        outbox.HasMessages
            ? throw new InvalidOperationException(
                "The outbox has messages to store; call SaveChangesAsync, which stores and publishes them")
            : result;

    public async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken ct = default
    )
    {
        var database = eventData.Context!.Database;
        if (outbox.HasMessages && database.CurrentTransaction == null)
            outboxTransaction = await database.BeginTransactionAsync(ct).ConfigureAwait(false);

        return result;
    }

    public async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken ct = default
    )
    {
        var database = eventData.Context!.Database;
        if (!outbox.HasMessages || database.CurrentTransaction is not { } transaction)
            return result;

        try
        {
            await outbox.Store(
                (NpgsqlConnection)database.GetDbConnection(),
                (NpgsqlTransaction)transaction.GetDbTransaction(),
                ct
            ).ConfigureAwait(false);

            if (outboxTransaction != null)
                await outboxTransaction.CommitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            await EndOutboxTransaction().ConfigureAwait(false);
        }

        return result;
    }

    public Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken ct = default) =>
        EndOutboxTransaction();

    public Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken ct = default) =>
        EndOutboxTransaction();

    public Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken ct = default
    ) =>
        outbox.PublishStored(ct);

    private async Task EndOutboxTransaction()
    {
        if (outboxTransaction == null)
            return;

        await outboxTransaction.DisposeAsync().ConfigureAwait(false);
        outboxTransaction = null;
    }
}

public static class OutboxConfig
{
    public static IServiceCollection AddDbContextOutbox(this IServiceCollection services) =>
        services.AddScoped<OutboxInterceptor>();

    public static DbContextOptionsBuilder UseOutbox(this DbContextOptionsBuilder options, IServiceProvider services) =>
        options.AddInterceptors(services.GetRequiredService<OutboxInterceptor>());

    public static MigrationBuilder CreateOutbox(this MigrationBuilder migrationBuilder, string schema,
        bool withProcessors)
    {
        migrationBuilder.Sql(new OutboxTable(schema).CreateScript(withProcessors));
        return migrationBuilder;
    }
}
