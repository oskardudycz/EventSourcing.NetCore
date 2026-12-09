using Core.PostgreSQL;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Core.EntityFramework.Outbox;

public class DbContextOutbox<TDbContext>(TDbContext dbContext, PostgreSQLOutbox outbox) where TDbContext : DbContext
{
    public TDbContext DbContext => dbContext;

    public void Publish(object message, string? streamId = null) =>
        outbox.Publish(message, streamId);

    public async Task SaveChangesAndPublish(CancellationToken ct = default)
    {
        var appTransaction = dbContext.Database.CurrentTransaction;
        var transaction = appTransaction ?? await dbContext.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        try
        {
            await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
            await outbox.Store(
                (NpgsqlConnection)dbContext.Database.GetDbConnection(),
                (NpgsqlTransaction)transaction.GetDbTransaction(),
                ct
            ).ConfigureAwait(false);

            if (appTransaction != null)
                return;

            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            if (appTransaction == null)
                await transaction.DisposeAsync().ConfigureAwait(false);
        }

        await outbox.PublishStored(ct).ConfigureAwait(false);
    }

    public Task PublishStored(CancellationToken ct = default) =>
        outbox.PublishStored(ct);
}

public static class OutboxConfig
{
    public static IServiceCollection AddDbContextOutbox<TDbContext>(this IServiceCollection services)
        where TDbContext : DbContext =>
        services.AddScoped<DbContextOutbox<TDbContext>>();

    public static MigrationBuilder CreateOutbox(this MigrationBuilder migrationBuilder, string schema,
        bool withProcessors)
    {
        migrationBuilder.Sql(new OutboxTable(schema).CreateScript(withProcessors));
        return migrationBuilder;
    }
}
