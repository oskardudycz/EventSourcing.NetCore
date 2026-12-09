using Core.Marten;
using JasperFx.Events.Daemon;
using Marten;
using Microsoft.Extensions.DependencyInjection;

namespace Orders.Api.Tests;

public sealed class OrdersStore(TestPostgres postgres): IAsyncDisposable
{
    private readonly ServiceProvider services = new ServiceCollection()
        .AddLogging()
        .AddMarten(
            new MartenConfig { ConnectionString = postgres.ConnectionString },
            options =>
            {
                options.ConfigureOrders();
                options.Events.DatabaseSchemaName = "orders_management_write";
                options.DatabaseSchemaName = "orders_management_read";
            },
            disableAsyncDaemon: true)
        .AddOrderStatusesSubscription()
        .Services
        .BuildServiceProvider();

    public IDocumentStore Store => services.GetRequiredService<IDocumentStore>();

    private IProjectionDaemon? daemon;

    public async Task WaitForViews(CancellationToken ct)
    {
        if (daemon == null)
        {
            daemon = await Store.BuildProjectionDaemonAsync();
            await daemon.StartAllAsync();
        }

        await daemon.WaitForNonStaleData(TimeSpan.FromSeconds(30));
    }

    public async Task<IReadOnlyList<DeadLetterEvent>> DeadLetters(string subscription, string streamId, CancellationToken ct)
    {
        await using var session = Store.QuerySession();
        var sequences = (await session.Events.FetchStreamAsync(streamId, token: ct)).Select(@event => @event.Sequence).ToArray();
        return await session.Query<DeadLetterEvent>()
            .Where(deadLetter => deadLetter.ProjectionName == subscription && deadLetter.EventSequence.IsOneOf(sequences))
            .ToListAsync(ct);
    }

    public async Task Append(string streamId, params object[] events)
    {
        await using var session = Store.LightweightSession();
        session.Events.Append(streamId, events);
        await session.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (daemon != null)
            await daemon.StopAllAsync();
        await services.DisposeAsync();
    }
}
