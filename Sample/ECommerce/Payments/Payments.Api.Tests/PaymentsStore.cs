using Core.Marten;
using Marten;
using Microsoft.Extensions.DependencyInjection;

namespace Payments.Api.Tests;

public sealed class PaymentsStore(TestPostgres postgres): IAsyncDisposable
{
    private readonly ServiceProvider services = new ServiceCollection()
        .AddMarten(
            new MartenConfig { ConnectionString = postgres.ConnectionString },
            options => options.ConfigurePayments(),
            disableAsyncDaemon: true)
        .Services
        .BuildServiceProvider();

    public IDocumentStore Store => services.GetRequiredService<IDocumentStore>();

    public async Task Append(string streamId, params object[] events)
    {
        await using var session = Store.LightweightSession();
        session.Events.Append(streamId, events);
        await session.SaveChangesAsync();
    }

    public ValueTask DisposeAsync() => services.DisposeAsync();
}
