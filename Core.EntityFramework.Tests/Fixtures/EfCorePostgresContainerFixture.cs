using Core.Testing.Fixtures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Core.EntityFramework.Tests.Fixtures;

public class EfCorePostgresContainerFixture<TContext>(PostgresContainerFixture postgresContainerFixture): IAsyncLifetime
    where TContext : DbContext
{
    private static readonly SemaphoreSlim Migrating = new(1, 1);

    public TContext DbContext { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var optionsBuilder = new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(postgresContainerFixture.DataSource);

        DbContext = (TContext)Activator.CreateInstance(typeof(TContext), optionsBuilder.Options)!;

        await Migrating.WaitAsync().ConfigureAwait(false);
        try
        {
            await DbContext.Database.MigrateAsync().ConfigureAwait(false);
        }
        finally
        {
            Migrating.Release();
        }
    }

    public ValueTask DisposeAsync() => DbContext.DisposeAsync();
}

