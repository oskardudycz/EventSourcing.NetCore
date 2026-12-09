using System.Collections.Concurrent;
using Core.Marten.Outbox;
using Core.Messaging;
using Core.PostgreSQL;
using Core.PostgreSQL.OffsetBased;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using JasperFx;
using Marten;
using Marten.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static Ogooreck.API.ApiSpecification;

namespace Core.Marten.Tests;

public record OrderPlaced(string OrderId);

public record Order(string Id, string Status);

public class MartenOutboxTests(PostgresContainerFixture postgres): IAsyncDisposable
{
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private readonly string schema = $"marten_{Guid.NewGuid():N}";
    private readonly ConcurrentQueue<object> published = new();
    private readonly ConcurrentQueue<object> handled = new();
    private readonly AppServices appServices = new();
    private ApiSpecification<MartenOutboxTests>? app;

    private IServiceProvider Services => appServices.Services;

    private async Task StartApp(bool offsetBased, params OutboxProcessor[] processors)
    {
        var services = new ServiceCollection();
        services
            .AddLogging()
            .AddSingleton(postgres.DataSource)
            .AddSingleton(new MessageMapping().Trust(typeof(OrderPlaced).Namespace!))
            .AddSingleton(new InMemoryMessageBusOptions(false))
            .AddSingleton<IMessageBus, InMemoryMessageBus>()
            .AddSingleton(new MessageHandler(typeof(OrderPlaced), "recorder", (_, envelope, _) =>
            {
                published.Enqueue(envelope.Message);
                return Task.CompletedTask;
            }))
            .AddMarten(options =>
            {
                options.Connection(postgres.ConnectionString);
                options.DatabaseSchemaName = schema;
                options.AutoCreateSchemaObjects = AutoCreate.All;
            })
            .UseOutbox();

        if (offsetBased)
            services.AddOffsetBasedOutbox(options => options.Schema = schema);
        else
            services.AddPublishAndDeleteOutbox(options => options.Schema = schema);
        foreach (var processor in processors)
            services.AddOutboxProcessor(processor);

        app = BusTestApp<MartenOutboxTests>.Specification(services)
            .Use(appServices)
            .Use(new OutboxPlugin(new FakeTimeProvider(DateTimeOffset.UtcNow)));
        await Step(_ => Services.GetRequiredService<IDocumentStore>().Storage.ApplyAllConfiguredChangesToDatabaseAsync());
    }

    private Task Step(Func<CancellationToken, Task> action) =>
        app!.Given().When(Action(step => action(step.CancellationToken))).Then([], ct);

    private Task PlaceOrder(string orderId, bool withDocument = true, bool withMessage = true) =>
        Step(async token =>
        {
            await using var scope = Services.CreateAsyncScope();
            var session = scope.ServiceProvider.GetRequiredService<IDocumentSession>();
            var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();

            if (withDocument)
                session.Insert(new Order(orderId, "placed"));
            if (withMessage)
                outbox.Publish(new OrderPlaced(orderId), orderId);

            await session.SaveChangesAsync(token);
        });

    private async Task<long> MessageRows()
    {
        await using var command = postgres.DataSource.CreateCommand($"select count(*) from \"{schema}\".messages");
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    private async Task<Order?> Load(string orderId)
    {
        await using var session = Services.GetRequiredService<IDocumentStore>().QuerySession();
        return await session.LoadAsync<Order>(orderId, ct);
    }

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        if (app != null)
            await app.DisposeAsync();
    }

    [Fact]
    public async Task MartenHandlerCommitsWithTheCheckpoint()
    {
        var processor = new OutboxProcessor("order-summaries", [typeof(OrderPlaced)], async (message, token) =>
        {
            var store = message.Services.GetRequiredService<IDocumentStore>();
            await using var session = store.LightweightSession(SessionOptions.ForTransaction(message.Transaction));
            var placed = (OrderPlaced)message.Envelope.Message;
            session.Store(new Order(placed.OrderId, "summarised"));
            await session.SaveChangesAsync(token);
            handled.Enqueue(placed);
        });
        await StartApp(offsetBased: true, processor);

        await PlaceOrder("order-1", withDocument: false);

        handled.ShouldHaveSingleItem();
        (await Load("order-1"))!.Status.ShouldBe("summarised");
        await using var checkpoint = postgres.DataSource.CreateCommand(
            $"select last_global_position from \"{schema}\".processors where processor_id = 'order-summaries'");
        ((long)(await checkpoint.ExecuteScalarAsync(ct))!).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task SaveChangesCommitsDocumentAndMessageTogether()
    {
        await StartApp(offsetBased: true);

        await PlaceOrder("order-1");

        (await Load("order-1")).ShouldNotBeNull();
        (await MessageRows()).ShouldBe(1);
    }

    [Fact]
    public async Task FailedMartenSaveStoresNoMessage()
    {
        await StartApp(offsetBased: false);
        await PlaceOrder("order-1", withMessage: false);

        await Should.ThrowAsync<Exception>(() => PlaceOrder("order-1"));

        (await MessageRows()).ShouldBe(0);
        published.ShouldBeEmpty();
    }

    [Fact]
    public async Task SaveChangesStoresMessagesWithoutDocuments()
    {
        await StartApp(offsetBased: true);

        await PlaceOrder("order-1", withDocument: false);

        (await MessageRows()).ShouldBe(1);
    }

    [Fact]
    public async Task SaveChangesPublishesAndDeletesAfterCommit()
    {
        await StartApp(offsetBased: false);

        await PlaceOrder("order-1");

        published.ShouldBe([new OrderPlaced("order-1")]);
        (await MessageRows()).ShouldBe(0);
    }

    [Fact]
    public async Task SaveChangesFeedsOffsetProcessors()
    {
        await StartApp(offsetBased: true, OutboxProcessor.Forwarder("forwarder", typeof(OrderPlaced)));

        await PlaceOrder("order-1");

        published.ShouldBe([new OrderPlaced("order-1")]);
    }

    [Fact]
    public async Task SaveChangesWithoutMessagesOnlySaves()
    {
        await StartApp(offsetBased: false);

        await PlaceOrder("order-1", withMessage: false);

        (await Load("order-1")).ShouldNotBeNull();
        (await MessageRows()).ShouldBe(0);
        published.ShouldBeEmpty();
    }

    [Fact]
    public async Task SecondSaveChangesDoesntRepublish()
    {
        await StartApp(offsetBased: false);

        await Step(async token =>
        {
            await using var scope = Services.CreateAsyncScope();
            var session = scope.ServiceProvider.GetRequiredService<IDocumentSession>();
            scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>().Publish(new OrderPlaced("order-1"), "order-1");
            await session.SaveChangesAsync(token);
            await session.SaveChangesAsync(token);
        });

        published.ShouldBe([new OrderPlaced("order-1")]);
    }
}
