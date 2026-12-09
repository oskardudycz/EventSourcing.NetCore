using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Messaging;
using Core.OpenTelemetry;
using Core.PostgreSQL.PublishAndDelete;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using Xunit;

namespace Core.PostgreSQL.Tests;

public class PublishAndDeleteOutboxTests(PostgresContainerFixture postgres)
{
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private Task<OutboxTestApp> StartApp(
        Action<PublishAndDeleteOutboxOptions>? configure = null,
        Action<IServiceCollection>? services = null
    ) =>
        OutboxTestApp.Start(
            postgres,
            (registered, schema) => registered.AddPublishAndDeleteOutbox(options =>
            {
                options.Schema = schema;
                configure?.Invoke(options);
            }),
            services
        );

    private static Task PlaceOrder(
        OutboxTestApp app,
        string orderId,
        object[] messages,
        string? streamId = null,
        bool commit = true,
        bool publishStored = true
    ) =>
        app.Step(ct => PlaceOrderNow(app, orderId, messages, streamId, commit, publishStored, ct));

    private static async Task PlaceOrderNow(
        OutboxTestApp app,
        string orderId,
        object[] messages,
        string? streamId,
        bool commit,
        bool publishStored,
        CancellationToken ct
    )
    {
        await using var scope = app.Services.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();

        await using var connection = await app.DataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await OutboxTestApp.InsertOrder(connection, transaction, app.Schema, orderId);
        foreach (var message in messages)
            outbox.Publish(message, streamId);
        await outbox.Store(connection, transaction, ct);

        if (commit)
            await transaction.CommitAsync(ct);
        else
            await transaction.RollbackAsync(ct);

        if (publishStored)
            await outbox.PublishStored(ct);
    }

    private static async Task<int> Sweep(OutboxTestApp app)
    {
        var published = 0;
        await app.Step(async ct => published = await app.Services.GetRequiredService<OutboxSweep>().Sweep(ct));
        return published;
    }

    [Fact]
    public async Task StoringTwoMessagesWithDataCommitsThemWithTheEntityAsStreamId()
    {
        await using var app = await StartApp();

        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1"), new OrderShipped("order-1")], "order-1",
            publishStored: false);

        (await app.Orders()).ShouldBe(["order-1"]);
        var rows = await app.Rows();
        rows.Count.ShouldBe(2);
        rows.ShouldAllBe(row => row.StreamId == "order-1");
        rows[1].GlobalPosition.ShouldBe(rows[0].GlobalPosition + 1);
        rows[1].TransactionId.ShouldBe(rows[0].TransactionId);
        rows.Select(row => row.MessageType).ShouldBe([typeof(OrderPlaced).FullName, typeof(OrderShipped).FullName]);
    }

    [Fact]
    public async Task RollingBackStoresNeitherDataNorMessages()
    {
        await using var app = await StartApp();

        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1", commit: false);

        (await app.Orders()).ShouldBeEmpty();
        (await app.Rows()).ShouldBeEmpty();
        app.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task MessageWithoutEntityIdGetsARandomStreamId()
    {
        await using var app = await StartApp();

        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1"), new OrderPlaced("order-2")],
            publishStored: false);

        var rows = await app.Rows();
        rows.ShouldAllBe(row => !string.IsNullOrEmpty(row.StreamId));
        rows[0].StreamId.ShouldNotBe(rows[1].StreamId);
    }

    [Fact]
    public async Task StoredMessageCarriesTheMessageContextToTheBus()
    {
        using var spans = new FinishedSpans();
        await using var app = await StartApp();
        var traceId = "";

        await app.Step(async ct =>
        {
            using var placing = ActivitySourceProvider.Instance.StartActivity("place order");
            using var context = MessageContext.Publishing("correlation-1", "causation-1", "customer-1");
            traceId = placing!.TraceId.ToString();
            await PlaceOrderNow(app, "order-1", [new OrderPlaced("order-1")], "order-1", true, false, ct);
        });

        var metadata = JsonSerializer.Deserialize<Dictionary<string, string>>((await app.Rows()).Single().Metadata)!;
        metadata[MessageContext.CorrelationId].ShouldBe("correlation-1");
        metadata[MessageContext.CausationId].ShouldBe("causation-1");
        metadata[MessageContext.CustomerId].ShouldBe("customer-1");
        metadata["traceparent"].ShouldContain(traceId);

        app.Services.GetRequiredService<PublishAndDeleteOutboxOptions>().GracePeriod = TimeSpan.Zero;
        await Sweep(app);

        var received = app.Received.ShouldHaveSingleItem();
        received.Metadata.CorrelationId.ShouldBe("correlation-1");
        received.TraceId.ShouldBe(traceId);
    }

    [Fact]
    public async Task StoredMessageUsesTheMappedTypeNameAndSerializer()
    {
        await using var app = await StartApp(services: services =>
            services.AddSingleton(new MessageMapping().Register<OrderPlaced>("order-placed")));

        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1", publishStored: false);

        var row = (await app.Rows()).Single();
        row.MessageType.ShouldBe("order-placed");
        var serializer = app.Services.GetRequiredService<MessageSerializer>();
        JsonNode.DeepEquals(
            JsonNode.Parse(row.Data),
            JsonNode.Parse(serializer.Write(new OrderPlaced("order-1")))
        ).ShouldBeTrue();
    }

    [Fact]
    public async Task PublishingAfterCommitSendsMessagesAndDeletesRows()
    {
        await using var app = await StartApp();

        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1"), new OrderShipped("order-1")], "order-1");

        app.Received.Select(each => each.Message).ShouldBe([new OrderPlaced("order-1"), new OrderShipped("order-1")]);
        (await app.Rows()).ShouldBeEmpty();
    }

    [Fact]
    public async Task RolledBackMessagesAreNeverPublished()
    {
        await using var app = await StartApp();

        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1", commit: false);

        app.Received.ShouldBeEmpty();
        (await app.Rows()).ShouldBeEmpty();
    }

    [Fact]
    public async Task FailedAfterCommitPublishKeepsRowsForTheSweep()
    {
        await using var app = await StartApp();
        var attempts = 0;
        app.OnPublish = _ =>
        {
            attempts++;
            throw new TimeoutException("broker is down");
        };

        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1");

        attempts.ShouldBe(3);
        app.Logs.Errors.ShouldHaveSingleItem().Message.ShouldContain("stays for the sweep");
        (await app.Rows()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task OnlyAcceptedMessagesAreDeleted()
    {
        await using var app = await StartApp();
        app.OnPublish = message => message is OrderShipped
            ? throw new TimeoutException("broker is down")
            : Task.CompletedTask;

        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1"), new OrderShipped("order-1")], "order-1");

        (await app.Rows()).ShouldHaveSingleItem().MessageType.ShouldBe(typeof(OrderShipped).FullName);
        app.Logs.Errors.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task SweepPublishesRowsOnceTheGracePeriodPasses()
    {
        await using var app = await StartApp();
        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1"), new OrderShipped("order-1")], "order-1",
            publishStored: false);
        await app.Passes(TimeSpan.FromMinutes(1));

        await Sweep(app);

        app.Received.Select(each => each.Message).ShouldBe([new OrderPlaced("order-1"), new OrderShipped("order-1")]);
        (await app.Rows()).ShouldBeEmpty();
    }

    [Fact]
    public async Task SweepLeavesRowsYoungerThanTheGracePeriod()
    {
        await using var app = await StartApp();
        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1", publishStored: false);

        (await Sweep(app)).ShouldBe(0);

        app.Received.ShouldBeEmpty();
        (await app.Rows()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task RowLockedSweepsShareRowsWithoutDuplicatesByDefault()
    {
        await using var app = await StartApp(options => options.GracePeriod = TimeSpan.Zero);
        var (first, second) = await SweepTwiceAtTheSameTime(app);

        first.ShouldBe(3);
        second.ShouldBe(0);
        app.Received.Select(each => each.Message).Distinct().Count().ShouldBe(3);
        app.Received.Count.ShouldBe(3);
    }

    [Fact]
    public async Task OnlyOneSingleSweepRunsAtATime()
    {
        await using var app = await StartApp(options =>
        {
            options.GracePeriod = TimeSpan.Zero;
            options.SweepLocking = SweepLocking.SingleSweep;
        });
        var (first, second) = await SweepTwiceAtTheSameTime(app);

        first.ShouldBe(3);
        second.ShouldBe(0);
        app.Received.Count.ShouldBe(3);
    }

    private async Task<(int First, int Second)> SweepTwiceAtTheSameTime(OutboxTestApp app)
    {
        await PlaceOrder(app, "order-1",
            [new OrderPlaced("order-1"), new OrderPlaced("order-2"), new OrderPlaced("order-3")],
            publishStored: false);
        var publishing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondSweepDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        app.OnPublish = async _ =>
        {
            publishing.TrySetResult();
            await secondSweepDone.Task;
        };

        var sweep = app.Services.GetRequiredService<OutboxSweep>();
        var first = sweep.Sweep(ct);
        await publishing.Task.WaitAsync(ct);
        var second = await sweep.Sweep(ct);
        secondSweepDone.SetResult();

        return (await first, second);
    }

    [Fact]
    public async Task UnlockedSweepPublishesLeftoverRows()
    {
        await using var app = await StartApp(options =>
        {
            options.GracePeriod = TimeSpan.Zero;
            options.SweepLocking = SweepLocking.None;
        });
        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1", publishStored: false);

        (await Sweep(app)).ShouldBe(1);

        app.Received.ShouldHaveSingleItem().Message.ShouldBe(new OrderPlaced("order-1"));
        (await app.Rows()).ShouldBeEmpty();
    }

    [Fact]
    public async Task SweepPublishesARowAcceptedOnTheSecondAttempt()
    {
        await using var app = await StartApp(options => options.GracePeriod = TimeSpan.Zero);
        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1", publishStored: false);
        var attempts = 0;
        app.OnPublish = _ => ++attempts == 1 ? throw new TimeoutException("broker hiccup") : Task.CompletedTask;

        (await Sweep(app)).ShouldBe(1);

        attempts.ShouldBe(2);
        (await app.Rows()).ShouldBeEmpty();
    }

    [Fact]
    public async Task SweepLeavesARowTheBusKeepsRefusing()
    {
        await using var app = await StartApp(options => options.GracePeriod = TimeSpan.Zero);
        await PlaceOrder(app, "order-1", [new OrderShipped("order-1"), new OrderPlaced("order-1")], "order-1",
            publishStored: false);
        var attempts = 0;
        app.OnPublish = message =>
        {
            if (message is not OrderShipped)
                return Task.CompletedTask;
            attempts++;
            throw new TimeoutException("broker refuses it");
        };

        (await Sweep(app)).ShouldBe(1);

        attempts.ShouldBe(3);
        app.Logs.Errors.ShouldHaveSingleItem().Message.ShouldContain("stays for the sweep");
        (await app.Rows()).ShouldHaveSingleItem().MessageType.ShouldBe(typeof(OrderShipped).FullName);
        app.Received.ShouldHaveSingleItem().Message.ShouldBe(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task DeadLetterRuleMovesTheRowAfterItsAttempts()
    {
        using var measurements = new RecordedMeasurements();
        await using var app = await StartApp(options =>
        {
            options.GracePeriod = TimeSpan.Zero;
            options.RetryPolicy = new RetryPolicy().DeadLetter<UnreadableMessageException>(afterAttempts: 3);
        });
        await PlaceOrder(app, "order-1", [new OrderShipped("order-1"), new OrderPlaced("order-1")], "order-1",
            publishStored: false);
        var attempts = 0;
        app.OnPublish = message =>
        {
            if (message is not OrderShipped)
                return Task.CompletedTask;
            attempts++;
            throw new UnreadableMessageException(nameof(OrderShipped), "broken");
        };

        await Sweep(app);

        attempts.ShouldBe(3);
        var deadLetter = (await app.DeadLetters()).ShouldHaveSingleItem();
        deadLetter.MessageType.ShouldBe(typeof(OrderShipped).FullName);
        deadLetter.Reason.ShouldContain("broken");
        measurements.Of(DeadLetterCount.Name).ShouldContain(measurement =>
            Equals(measurement.Tags["messaging.destination.name"], OutboxPublisher.DeadLetterProcessor)
            && Equals(measurement.Tags["message.type"], typeof(OrderShipped).FullName));
        app.Received.ShouldHaveSingleItem().Message.ShouldBe(new OrderPlaced("order-1"));
        (await app.Rows()).ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadLetterRuleWithoutRetriesMovesTheRowAtOnce()
    {
        await using var app = await StartApp(options =>
        {
            options.GracePeriod = TimeSpan.Zero;
            options.RetryPolicy = new RetryPolicy().DeadLetter<InvalidOperationException>(afterAttempts: 1);
        });
        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1", publishStored: false);
        var attempts = 0;
        app.OnPublish = _ =>
        {
            attempts++;
            throw new InvalidOperationException("no route");
        };

        await Sweep(app);

        attempts.ShouldBe(1);
        (await app.DeadLetters()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task OtherErrorsFallBackToTheDefault()
    {
        await using var app = await StartApp(options =>
        {
            options.GracePeriod = TimeSpan.Zero;
            options.RetryPolicy = new RetryPolicy().DeadLetter<InvalidOperationException>(afterAttempts: 1);
        });
        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1", publishStored: false);
        var attempts = 0;
        app.OnPublish = _ =>
        {
            attempts++;
            throw new TimeoutException("broker is down");
        };

        await Sweep(app);

        attempts.ShouldBe(3);
        (await app.Rows()).Count.ShouldBe(1);
        (await app.DeadLetters()).ShouldBeEmpty();
    }

    [Fact]
    public async Task AfterCommitPublishDeadLettersOnAMatchingRule()
    {
        await using var app = await StartApp(options =>
            options.RetryPolicy = new RetryPolicy().DeadLetter<InvalidOperationException>(afterAttempts: 1));
        app.OnPublish = _ => throw new InvalidOperationException("no route");

        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1");

        (await app.DeadLetters()).ShouldHaveSingleItem();
        (await app.Rows()).ShouldBeEmpty();
    }

    [Fact]
    public async Task SweepMethodWorksWithoutAHostedService()
    {
        await using var app = await StartApp(options => options.GracePeriod = TimeSpan.Zero);
        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1"), new OrderShipped("order-1")], "order-1",
            publishStored: false);

        var timerFunction = app.Services.GetRequiredService<OutboxSweep>();
        var published = 0;
        await app.Step(async token => published = await timerFunction.Sweep(token));

        published.ShouldBe(2);
        (await app.Rows()).ShouldBeEmpty();
    }

    [Fact]
    public async Task HostedSweepPublishesLeftoverRowsOnceTheGracePeriodPasses()
    {
        await using var app = await StartApp(services: services => services.AddOutboxSweepService());
        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1", publishStored: false);
        app.Received.ShouldBeEmpty();

        await app.Passes(TimeSpan.FromMinutes(1));

        app.Received.ShouldHaveSingleItem().Message.ShouldBe(new OrderPlaced("order-1"));
        (await app.Rows()).ShouldBeEmpty();
    }

    [Fact]
    public void DefaultsAreOneMinuteGraceFiveSecondSweepAndRowLocks()
    {
        var defaults = new PublishAndDeleteOutboxOptions();

        defaults.GracePeriod.ShouldBe(TimeSpan.FromMinutes(1));
        defaults.SweepInterval.ShouldBe(TimeSpan.FromSeconds(5));
        defaults.SweepLocking.ShouldBe(SweepLocking.RowLocks);

        var configured = new PublishAndDeleteOutboxOptions
        {
            GracePeriod = TimeSpan.FromSeconds(10),
            SweepInterval = TimeSpan.FromSeconds(1),
            SweepLocking = SweepLocking.SingleSweep
        };
        configured.GracePeriod.ShouldBe(TimeSpan.FromSeconds(10));
        configured.SweepInterval.ShouldBe(TimeSpan.FromSeconds(1));
        configured.SweepLocking.ShouldBe(SweepLocking.SingleSweep);
    }

    [Fact]
    public async Task StoringNoMessagesWritesNothing()
    {
        await using var app = await StartApp();

        await PlaceOrder(app, "order-1", [], "order-1");

        (await app.Orders()).ShouldBe(["order-1"]);
        (await app.Rows()).ShouldBeEmpty();
        app.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task SchemaNameIsRespected()
    {
        await using var app = await StartApp();

        await using var command = app.DataSource.CreateCommand(
            "select table_name from information_schema.tables where table_schema = $1 order by table_name");
        command.Parameters.Add(new NpgsqlParameter { Value = app.Schema });
        await using var reader = await command.ExecuteReaderAsync(ct);
        var tables = new List<string>();
        while (await reader.ReadAsync(ct))
            tables.Add(reader.GetString(0));

        tables.ShouldBe(["dead_letters", "messages", "orders"]);
    }

    [Fact]
    public async Task SweepOnEmptyTableReturnsZero()
    {
        await using var app = await StartApp(options => options.GracePeriod = TimeSpan.Zero);

        (await Sweep(app)).ShouldBe(0);
    }

    [Fact]
    public async Task DeadLetterRowKeepsTheOriginalColumns()
    {
        await using var app = await StartApp(options =>
            options.RetryPolicy = new RetryPolicy().DeadLetter<InvalidOperationException>(afterAttempts: 1));
        app.OnPublish = _ => throw new InvalidOperationException("no route");
        await PlaceOrder(app, "order-1", [new OrderPlaced("order-1")], "order-1", publishStored: false);
        var stored = (await app.Rows()).Single();

        app.Services.GetRequiredService<PublishAndDeleteOutboxOptions>().GracePeriod = TimeSpan.Zero;
        await Sweep(app);

        var deadLetter = (await app.DeadLetters()).ShouldHaveSingleItem();
        deadLetter.MessageId.ShouldBe(stored.MessageId);
        deadLetter.MessageType.ShouldBe(stored.MessageType);
        deadLetter.Processor.ShouldBe("publish");
        deadLetter.Reason.ShouldBe("no route");
        deadLetter.DeadLettered.ShouldBeGreaterThan(DateTime.MinValue);
    }
}
