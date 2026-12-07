using System.Diagnostics;
using Core.Marten;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Marten.Events;
using Marten.Integration.Tests.TestsInfrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Xunit;

namespace Marten.Integration.Tests.Subscriptions;

public abstract class StoreSubscriptionTest(PostgresContainerFixture postgres)
    : MartenTest(postgres.ConnectionString, false)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private IHost? app;

    protected MessageCatcher Messages { get; } = new();

    protected FinishedSpans FinishedSpans { get; } = new();

    protected RecordedMeasurements Measurements { get; } = new();

    protected NpgsqlDataSource DataSource => postgres.DataSource;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected IDocumentStore Store => app!.Services.GetRequiredService<IDocumentStore>();

    protected IDocumentSession OpenSession() => app!.Services.GetRequiredService<ISessionFactory>().OpenSession();

    protected async Task StartApp(Action<IServiceCollection> configure)
    {
        var builder = new HostApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Services.AddLogging().AddMarten(new MartenConfig
        {
            ConnectionString = ConnectionString,
            WriteModelSchema = SchemaName,
            ReadModelSchema = SchemaName,
            SubscriptionRetryInterval = TimeSpan.FromMilliseconds(10)
        }, options => options.Projections.StopAndDrainTimeout = TimeSpan.FromMilliseconds(200));
        configure(builder.Services);

        var built = builder.Build();
        try
        {
            await built.StartAsync(Ct);
        }
        catch
        {
            built.Dispose();
            throw;
        }

        app = built;
    }

    protected async Task<string> Append(params object[] events)
    {
        var streamId = GenerateRandomId();

        await using var session = OpenSession();
        session.Events.StartStream(streamId, events);
        await session.SaveChangesAsync(Ct);

        return streamId;
    }

    protected Task CaughtUp() =>
        Store.WaitForNonStaleProjectionDataAsync(Timeout);

    protected async Task<IReadOnlyList<Activity>> ChildrenOf(string parentName)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (FinishedSpans.All.All(span => span.DisplayName != parentName))
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException(
                    $"No span named {parentName} in {string.Join(", ", FinishedSpans.All.Select(span => span.DisplayName))}");

            await Task.Delay(10, Ct);
        }

        var spans = FinishedSpans.All;
        var parent = spans.First(span => span.DisplayName == parentName);

        return spans
            .Where(span => span.ParentSpanId == parent.SpanId)
            .OrderBy(span => span.StartTimeUtc)
            .ToList();
    }

    public override async ValueTask DisposeAsync()
    {
        if (app != null)
        {
            await app.StopAsync();
            app.Dispose();
        }

        FinishedSpans.Dispose();
        Measurements.Dispose();

        await base.DisposeAsync();
    }
}
