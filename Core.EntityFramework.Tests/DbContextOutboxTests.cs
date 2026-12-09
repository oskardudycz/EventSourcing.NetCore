using System.Collections.Concurrent;
using Core.EntityFramework.Outbox;
using Core.EntityFramework.Tests.Fixtures;
using Core.Messaging;
using Core.PostgreSQL;
using Core.PostgreSQL.OffsetBased;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static Ogooreck.API.ApiSpecification;
using OutboxMigration = Core.EntityFramework.Tests.Migrations.Outbox;

namespace Core.EntityFramework.Tests;

public record CartOpened(Guid CartId);

public class DbContextOutboxTests(
    PostgresContainerFixture postgres,
    EfCorePostgresContainerFixture<TestDbContext> migrated
): IClassFixture<EfCorePostgresContainerFixture<TestDbContext>>, IAsyncDisposable
{
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private readonly Guid cartId = Guid.CreateVersion7();
    private readonly ConcurrentQueue<CartOpened> published = new();
    private readonly ConcurrentQueue<CartOpened> handled = new();
    private readonly AppServices appServices = new();
    private ApiSpecification<DbContextOutboxTests>? app;

    private IServiceProvider Services => appServices.Services;

    private IReadOnlyList<CartOpened> PublishedForThisCart => published.Where(each => each.CartId == cartId).ToList();

    private async Task StartApp(bool offsetBased, params OutboxProcessor[] processors)
    {
        _ = migrated.DbContext;
        var services = new ServiceCollection();
        services
            .AddLogging()
            .AddSingleton(postgres.DataSource)
            .AddDbContext<TestDbContext>((sp, options) => options.UseNpgsql(postgres.DataSource).UseOutbox(sp))
            .AddDbContextOutbox()
            .AddSingleton(new MessageMapping().Trust(typeof(CartOpened).Namespace!))
            .AddSingleton(new InMemoryMessageBusOptions(false))
            .AddSingleton<IMessageBus, InMemoryMessageBus>()
            .AddSingleton(new MessageHandler(typeof(CartOpened), "recorder", (_, envelope, _) =>
            {
                published.Enqueue((CartOpened)envelope.Message);
                return Task.CompletedTask;
            }));

        if (offsetBased)
            services.AddOffsetBasedOutbox(options =>
            {
                options.Schema = OutboxMigration.OffsetBasedSchema;
                options.CreateSchema = false;
            });
        else
            services.AddPublishAndDeleteOutbox(options =>
            {
                options.Schema = OutboxMigration.PublishAndDeleteSchema;
                options.CreateSchema = false;
            });
        foreach (var processor in processors)
            services.AddOutboxProcessor(processor);

        app = BusTestApp<DbContextOutboxTests>.Specification(services)
            .Use(appServices)
            .Use(new OutboxPlugin(new FakeTimeProvider(DateTimeOffset.UtcNow)));
        await Step(_ => Task.CompletedTask);
    }

    private Task Step(Func<CancellationToken, Task> action) =>
        app!.Given().When(Action(step => action(step.CancellationToken))).Then([], ct);

    private Task OpenCart(Guid id, bool withMessage = true) =>
        Step(async token =>
        {
            await using var scope = Services.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();

            dbContext.ShoppingCarts.Add(new ShoppingCart { Id = id, ClientId = Guid.CreateVersion7() });
            if (withMessage)
                outbox.Publish(new CartOpened(id), id.ToString());

            await dbContext.SaveChangesAsync(token);
        });

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        if (app != null)
            await app.DisposeAsync();
    }

    private async Task<long> MessageRows(string schema)
    {
        await using var command = postgres.DataSource.CreateCommand(
            $"select count(*) from \"{schema}\".messages where stream_id = $1");
        command.Parameters.Add(new NpgsqlParameter { Value = cartId.ToString() });
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }

    private async Task<bool> CartExists()
    {
        await using var command = postgres.DataSource.CreateCommand(
            "select count(*) from \"ShoppingCarts\" where \"Id\" = $1");
        command.Parameters.Add(new NpgsqlParameter { Value = cartId });
        return (long)(await command.ExecuteScalarAsync(ct))! == 1;
    }

    [Fact]
    public async Task DbContextHandlerCommitsWithTheCheckpoint()
    {
        var name = $"carts-{Guid.NewGuid():N}";
        var processor = new OutboxProcessor(name, [typeof(CartOpened)], async (message, token) =>
        {
            var opened = (CartOpened)message.Envelope.Message;
            if (opened.CartId != cartId)
                return;

            await using var dbContext = new TestDbContext(
                new DbContextOptionsBuilder<TestDbContext>().UseNpgsql(message.Connection).Options);
            await dbContext.Database.UseTransactionAsync(message.Transaction, token);
            dbContext.ShoppingCarts.Add(new ShoppingCart { Id = opened.CartId, ClientId = Guid.CreateVersion7() });
            await dbContext.SaveChangesAsync(token);
            handled.Enqueue(opened);
        });
        await StartApp(offsetBased: true, processor);

        await Step(async token =>
        {
            await using var connection = await postgres.DataSource.OpenConnectionAsync(token);
            await using var transaction = await connection.BeginTransactionAsync(token);
            await using var scope = Services.CreateAsyncScope();
            var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();
            outbox.Publish(new CartOpened(cartId), cartId.ToString());
            await outbox.Store(connection, transaction, token);
            await transaction.CommitAsync(token);
        });

        handled.ShouldHaveSingleItem();
        (await CartExists()).ShouldBeTrue();
        await using var checkpoint = postgres.DataSource.CreateCommand(
            $"""
             select p.last_global_position >= m.global_position
             from "{OutboxMigration.OffsetBasedSchema}".processors p, "{OutboxMigration.OffsetBasedSchema}".messages m
             where p.processor_id = $1 and m.stream_id = $2
             """);
        checkpoint.Parameters.Add(new NpgsqlParameter { Value = name });
        checkpoint.Parameters.Add(new NpgsqlParameter { Value = cartId.ToString() });
        ((bool)(await checkpoint.ExecuteScalarAsync(ct))!).ShouldBeTrue();
    }

    [Fact]
    public async Task SaveChangesCommitsEntityAndMessageTogether()
    {
        await StartApp(offsetBased: true);

        await OpenCart(cartId);

        (await CartExists()).ShouldBeTrue();
        (await MessageRows(OutboxMigration.OffsetBasedSchema)).ShouldBe(1);
    }

    [Fact]
    public async Task FailedSaveStoresNoMessage()
    {
        await StartApp(offsetBased: false);
        await OpenCart(cartId, withMessage: false);

        await Should.ThrowAsync<DbUpdateException>(() => OpenCart(cartId));

        (await MessageRows(OutboxMigration.PublishAndDeleteSchema)).ShouldBe(0);
        PublishedForThisCart.ShouldBeEmpty();
    }

    [Fact]
    public async Task AppTransactionDelaysPublishingUntilItsCommit()
    {
        await StartApp(offsetBased: false);
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        dbContext.ShoppingCarts.Add(new ShoppingCart { Id = cartId, ClientId = Guid.CreateVersion7() });
        outbox.Publish(new CartOpened(cartId), cartId.ToString());
        await dbContext.SaveChangesAsync(ct);

        PublishedForThisCart.ShouldBeEmpty();
        (await MessageRows(OutboxMigration.PublishAndDeleteSchema)).ShouldBe(0);

        await Step(token => transaction.CommitAsync(token));

        PublishedForThisCart.ShouldBe([new CartOpened(cartId)]);
        (await MessageRows(OutboxMigration.PublishAndDeleteSchema)).ShouldBe(0);
    }

    [Fact]
    public async Task RolledBackAppTransactionPublishesNothing()
    {
        await StartApp(offsetBased: false);
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);
        dbContext.ShoppingCarts.Add(new ShoppingCart { Id = cartId, ClientId = Guid.CreateVersion7() });
        outbox.Publish(new CartOpened(cartId), cartId.ToString());
        await dbContext.SaveChangesAsync(ct);

        await Step(token => transaction.RollbackAsync(token));

        PublishedForThisCart.ShouldBeEmpty();
        (await MessageRows(OutboxMigration.PublishAndDeleteSchema)).ShouldBe(0);
        (await CartExists()).ShouldBeFalse();
    }

    [Fact]
    public async Task SaveChangesPublishesAndDeletesAfterCommit()
    {
        await StartApp(offsetBased: false);

        await OpenCart(cartId);

        PublishedForThisCart.ShouldBe([new CartOpened(cartId)]);
        (await MessageRows(OutboxMigration.PublishAndDeleteSchema)).ShouldBe(0);
        (await CartExists()).ShouldBeTrue();
    }

    [Fact]
    public async Task SaveChangesFeedsOffsetProcessors()
    {
        await StartApp(offsetBased: true,
            OutboxProcessor.Forwarder($"forwarder-{Guid.NewGuid():N}", typeof(CartOpened)));

        await OpenCart(cartId);

        PublishedForThisCart.ShouldBe([new CartOpened(cartId)]);
    }

    [Fact]
    public async Task MessagesWithoutEntityChangesAreStored()
    {
        await StartApp(offsetBased: true);

        await Step(async token =>
        {
            await using var scope = Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>()
                .Publish(new CartOpened(cartId), cartId.ToString());
            await scope.ServiceProvider.GetRequiredService<TestDbContext>().SaveChangesAsync(token);
        });

        (await MessageRows(OutboxMigration.OffsetBasedSchema)).ShouldBe(1);
    }

    [Fact]
    public async Task SynchronousSaveChangesWithMessagesFailsInsteadOfDroppingThem()
    {
        await StartApp(offsetBased: false);
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        dbContext.ShoppingCarts.Add(new ShoppingCart { Id = cartId, ClientId = Guid.CreateVersion7() });
        scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>().Publish(new CartOpened(cartId), cartId.ToString());

        Should.Throw<InvalidOperationException>(() => dbContext.SaveChanges())
            .Message.ShouldContain("SaveChangesAsync");

        (await CartExists()).ShouldBeFalse();
    }

    [Fact]
    public async Task SaveChangesWithoutMessagesOnlySaves()
    {
        await StartApp(offsetBased: false);

        await OpenCart(cartId, withMessage: false);

        (await CartExists()).ShouldBeTrue();
        PublishedForThisCart.ShouldBeEmpty();
    }

    [Fact]
    public async Task SecondSaveChangesDoesntRepublish()
    {
        await StartApp(offsetBased: false);

        await Step(async token =>
        {
            await using var scope = Services.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            dbContext.ShoppingCarts.Add(new ShoppingCart { Id = cartId, ClientId = Guid.CreateVersion7() });
            scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>().Publish(new CartOpened(cartId), cartId.ToString());
            await dbContext.SaveChangesAsync(token);
            await dbContext.SaveChangesAsync(token);
        });

        PublishedForThisCart.ShouldBe([new CartOpened(cartId)]);
    }
}
