using System.Collections.Concurrent;
using Core.Messaging;
using Core.PostgreSQL.OffsetBased;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Shouldly;
using Xunit;

namespace Core.PostgreSQL.Tests;

public record Handled(string Instance, string Processor, object Message, long GlobalPosition);

public class OffsetBasedOutboxTests(PostgresContainerFixture postgres)
{
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private readonly ConcurrentQueue<Handled> handled = new();
    private readonly string name = $"orders-{Guid.NewGuid():N}";

    private IReadOnlyList<Handled> HandledBy(string processor) =>
        handled.Where(each => each.Processor == processor).ToList();

    private IReadOnlyList<object> HandledMessages => handled.Select(each => each.Message).ToList();

    private OutboxProcessor Recording(
        string? processor = null,
        Type[]? types = null,
        Func<ProcessorMessage, Task>? handle = null,
        ProcessorStart start = ProcessorStart.Beginning,
        string instance = "app"
    ) =>
        new(processor ?? name, types ?? [typeof(OrderPlaced), typeof(OrderShipped)], async (message, _) =>
        {
            if (handle != null)
                await handle(message);
            handled.Enqueue(new Handled(instance, processor ?? name, message.Envelope.Message,
                (long)message.Envelope.Metadata.LogPosition!.Value));
        }, start);

    private Task<OutboxTestApp> StartApp(
        string? schema = null,
        Action<OffsetBasedOutboxOptions>? configure = null,
        FakeTimeProvider? clock = null,
        params OutboxProcessor[] processors
    ) =>
        OutboxTestApp.Start(
            postgres,
            (services, appSchema) =>
            {
                services.AddOffsetBasedOutbox(options =>
                {
                    options.Schema = appSchema;
                    options.RetryInterval = TimeSpan.Zero;
                    configure?.Invoke(options);
                });
                foreach (var processor in processors)
                    services.AddOutboxProcessor(processor);
            },
            schema: schema,
            clock: clock
        );

    private Task Commit(OutboxTestApp app, params object[] messages) =>
        app.Step(async token =>
        {
            await using var scope = app.Services.CreateAsyncScope();
            var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();

            await using var connection = await app.DataSource.OpenConnectionAsync(token);
            await using var transaction = await connection.BeginTransactionAsync(token);

            foreach (var message in messages)
                outbox.Publish(message, "order-1");
            await outbox.Store(connection, transaction, token);

            await transaction.CommitAsync(token);
        });

    private Task Reset(OutboxTestApp app, long? toGlobalPosition = null) =>
        app.Step(token => app.Services.GetRequiredService<OutboxProcessors>().Reset(name, toGlobalPosition, token));

    private static OrderPlaced[] Orders(int count, int from = 1) =>
        Enumerable.Range(from, count).Select(number => new OrderPlaced($"order-{number}")).ToArray();

    private static async Task<(ulong TransactionId, long GlobalPosition, string Status, string InstanceId)?>
        ProcessorRow(OutboxTestApp app, string processor)
    {
        await using var command = app.DataSource.CreateCommand(
            $"select last_transaction_id, last_global_position, status, instance_id from \"{app.Schema}\".processors where processor_id = $1");
        command.Parameters.Add(new NpgsqlParameter { Value = processor });
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;
        return (await reader.GetFieldValueAsync<ulong>(0), reader.GetInt64(1), reader.GetString(2), reader.GetString(3));
    }

    private static async Task<long> CheckpointOf(OutboxTestApp app, string processor) =>
        (await ProcessorRow(app, processor))?.GlobalPosition ?? -1;

    private static async Task<IReadOnlyList<string>> Query(OutboxTestApp app, string sql)
    {
        await using var command = app.DataSource.CreateCommand(sql);
        command.Parameters.Add(new NpgsqlParameter { Value = app.Schema });
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
            values.Add(reader.GetString(0));
        return values;
    }

    private static Task<IReadOnlyList<string>> Tables(OutboxTestApp app) =>
        Query(app, "select table_name::text from information_schema.tables where table_schema = $1 order by table_name");

    private static Task<IReadOnlyList<string>> Columns(OutboxTestApp app) =>
        Query(app,
            "select column_name || ' ' || data_type from information_schema.columns where table_schema = $1 and table_name = 'messages' order by ordinal_position");

    private static async Task FailFirstCheckpointStore(OutboxTestApp app)
    {
        await using var command = app.DataSource.CreateCommand(
            $"""
             create sequence "{app.Schema}".checkpoint_failures;
             create function "{app.Schema}".fail_first_checkpoint() returns trigger language plpgsql as $$
             begin
                 if new.last_global_position <> old.last_global_position
                    and nextval('"{app.Schema}".checkpoint_failures') = 1 then
                     raise exception 'checkpoint store failed' using errcode = '40001';
                 end if;
                 return new;
             end $$;
             create trigger fail_first_checkpoint before update on "{app.Schema}".processors
                 for each row execute function "{app.Schema}".fail_first_checkpoint();
             """);
        await command.ExecuteNonQueryAsync();
    }

    private static Func<ProcessorMessage, Task> WritesReadModel(string schema) =>
        async message =>
        {
            await using var command = new NpgsqlCommand(
                $"insert into \"{schema}\".orders(id) values ($1)", message.Connection, message.Transaction);
            command.Parameters.Add(new NpgsqlParameter { Value = ((OrderPlaced)message.Envelope.Message).OrderId });
            await command.ExecuteNonQueryAsync();
        };

    [Fact]
    public async Task OffsetBasedStartCreatesMessagesProcessorsAndDeadLetterTables()
    {
        await using var app = await StartApp();

        (await Tables(app)).ShouldBe(["dead_letters", "messages", "orders", "processors"]);
        (await Query(app,
                "select sequence_name::text from information_schema.sequences where sequence_schema = $1"))
            .ShouldBe(["messages_global_position"]);
    }

    [Fact]
    public async Task PublishAndDeleteStartCreatesNoProcessorsTable()
    {
        await using var app = await OutboxTestApp.Start(postgres,
            (services, schema) => services.AddPublishAndDeleteOutbox(options => options.Schema = schema));

        (await Tables(app)).ShouldBe(["dead_letters", "messages", "orders"]);
    }

    [Fact]
    public async Task StartingTwiceKeepsStoredRows()
    {
        await using var first = await StartApp(processors: Recording());
        await Commit(first, Orders(2));
        var checkpoint = await ProcessorRow(first, name);

        await using var second = await StartApp(first.Schema);

        (await second.Rows()).Count.ShouldBe(2);
        (await ProcessorRow(second, name))!.Value.GlobalPosition.ShouldBe(checkpoint!.Value.GlobalPosition);
    }

    [Fact]
    public async Task BothStylesHaveTheSameMessagesColumns()
    {
        await using var offsetBased = await StartApp();
        await using var publishAndDelete = await OutboxTestApp.Start(postgres,
            (services, schema) => services.AddPublishAndDeleteOutbox(options => options.Schema = schema));

        (await Columns(publishAndDelete)).ShouldBe(await Columns(offsetBased));
    }

    [Fact]
    public async Task ProcessorHandlesOneTransactionsMessagesInOrder()
    {
        await using var app = await StartApp(processors: Recording());

        await Commit(app, Orders(3));

        HandledMessages.ShouldBe(Orders(3));
        handled.Select(each => each.GlobalPosition).ShouldBeInOrder();
    }

    [Fact]
    public async Task LateCommittingTransactionIsNotSkipped()
    {
        await using var app = await StartApp(processors: Recording());
        var serializer = app.Services.GetRequiredService<MessageSerializer>();
        var table = app.Services.GetRequiredService<OutboxTable>();

        await using var first = await app.DataSource.OpenConnectionAsync(ct);
        await using var firstTransaction = await first.BeginTransactionAsync(ct);
        var firstOutbox = new PostgreSQLOutbox(serializer, table, app.DataSource, app.Clock);
        firstOutbox.Publish(new OrderPlaced("started-first"));
        await firstOutbox.Store(first, firstTransaction, ct);

        await app.Step(async token =>
        {
            await using var second = await app.DataSource.OpenConnectionAsync(token);
            await using var secondTransaction = await second.BeginTransactionAsync(token);
            var secondOutbox = new PostgreSQLOutbox(serializer, table, app.DataSource, app.Clock);
            secondOutbox.Publish(new OrderPlaced("started-second"));
            await secondOutbox.Store(second, secondTransaction, token);
            await secondTransaction.CommitAsync(token);
        });
        handled.ShouldBeEmpty();

        await app.Step(token => firstTransaction.CommitAsync(token));

        HandledMessages.ShouldBe([new OrderPlaced("started-first"), new OrderPlaced("started-second")]);
    }

    [Fact]
    public async Task RolledBackPositionsDontStopProcessing()
    {
        await using var app = await StartApp(processors: Recording());
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();
            await using var connection = await app.DataSource.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            outbox.Publish(new OrderPlaced("rolled-back"));
            await outbox.Store(connection, transaction, ct);
            await transaction.RollbackAsync(ct);
        }

        await Commit(app, Orders(2));

        HandledMessages.ShouldBe(Orders(2));
    }

    [Fact]
    public async Task ProcessorFindsItsTypeAfterManyOthers()
    {
        await using var app = await StartApp(processors: Recording(types: [typeof(OrderPlaced)]));

        await Commit(app, Enumerable.Range(1, 250).Select(number => (object)new OrderShipped($"order-{number}"))
            .Append(new OrderPlaced("order-251")).ToArray());

        handled.ShouldHaveSingleItem().Message.ShouldBe(new OrderPlaced("order-251"));
        (await CheckpointOf(app, name)).ShouldBeGreaterThanOrEqualTo(handled.Single().GlobalPosition);
    }

    [Fact]
    public async Task TwoProcessorsEachHandleTheMessageOnce()
    {
        await using var app = await StartApp(processors: [Recording("first"), Recording("second")]);

        await Commit(app, new OrderPlaced("order-1"));

        HandledBy("first").ShouldHaveSingleItem();
        HandledBy("second").ShouldHaveSingleItem();
        (await CheckpointOf(app, "first")).ShouldBeGreaterThan(0);
        (await CheckpointOf(app, "second")).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task RestartContinuesFromTheCheckpoint()
    {
        var schema = OutboxTestApp.NewSchema();
        await using (var first = await StartApp(schema, processors: Recording()))
        {
            await Commit(first, Orders(5));
            (await CheckpointOf(first, name)).ShouldBe(handled.Last().GlobalPosition);
        }

        await using var restarted = await StartApp(schema, processors: Recording());
        await Commit(restarted, Orders(1, from: 6));

        HandledMessages.Skip(5).ShouldBe([new OrderPlaced("order-6")]);
    }

    [Fact]
    public async Task ConsumerReadsFromTheEarliestCheckpoint()
    {
        var schema = OutboxTestApp.NewSchema();
        await using (var first = await StartApp(schema, processors: Recording("ahead")))
            await Commit(first, Orders(3));

        await using var restarted = await StartApp(schema, processors: [Recording("ahead"), Recording("behind")]);

        HandledBy("behind").Count.ShouldBe(3);
        HandledBy("ahead").Count.ShouldBe(3);
    }

    [Fact]
    public async Task NewProcessorStartsAtTheBeginning()
    {
        var schema = OutboxTestApp.NewSchema();
        await using (var first = await StartApp(schema))
            await Commit(first, Orders(3));

        await using var restarted = await StartApp(schema, processors: Recording("added"));

        HandledMessages.ShouldBe(Orders(3));
    }

    [Fact]
    public async Task ProcessorStartingAtTheEndSkipsExistingMessages()
    {
        var schema = OutboxTestApp.NewSchema();
        await using (var first = await StartApp(schema))
            await Commit(first, Orders(3));

        await using var restarted = await StartApp(schema, processors: Recording(start: ProcessorStart.End));
        await Commit(restarted, Orders(1, from: 4));

        HandledMessages.ShouldBe([new OrderPlaced("order-4")]);
    }

    [Fact]
    public async Task StoredCheckpointWinsOverStartAtTheEnd()
    {
        var schema = OutboxTestApp.NewSchema();
        await using (var first = await StartApp(schema, processors: Recording(start: ProcessorStart.End)))
            await Commit(first, Orders(1));

        await using (var stopped = await StartApp(schema))
            await Commit(stopped, Orders(2, from: 2));

        await using var restarted = await StartApp(schema, processors: Recording(start: ProcessorStart.End));

        HandledMessages.ShouldBe(Orders(3));
    }

    [Fact]
    public async Task HandlerRowAndCheckpointCommitTogether()
    {
        var schema = OutboxTestApp.NewSchema();
        await using var app = await StartApp(schema,
            processors: Recording(types: [typeof(OrderPlaced)], handle: WritesReadModel(schema)));

        await Commit(app, new OrderPlaced("order-1"));

        (await CheckpointOf(app, name)).ShouldBe(handled.Single().GlobalPosition);
        (await app.Orders()).ShouldBe(["order-1"]);
    }

    [Fact]
    public async Task FailedCheckpointRollsBackTheHandlerRow()
    {
        var schema = OutboxTestApp.NewSchema();
        await using var app = await StartApp(schema,
            processors: Recording(types: [typeof(OrderPlaced)], handle: WritesReadModel(schema)));
        await FailFirstCheckpointStore(app);

        await Commit(app, new OrderPlaced("order-1"));

        handled.Count.ShouldBe(2);
        (await CheckpointOf(app, name)).ShouldBe(handled.Last().GlobalPosition);
        (await app.Orders()).ShouldBe(["order-1"]);
        app.Logs.Errors.ShouldHaveSingleItem().Message.ShouldContain("failed; it continues from its checkpoint");
    }

    [Fact]
    public async Task MovedCheckpointMakesTheProcessorReload()
    {
        OutboxTestApp? running = null;
        var moved = false;
        await using var app = running = await StartApp(processors: Recording(handle: async message =>
        {
            if (message.Envelope.Message is OrderShipped && !moved)
            {
                moved = true;
                await running!.Services.GetRequiredService<OutboxProcessors>().Reset(name);
            }
        }));
        await Commit(app, new OrderPlaced("order-1"));

        await Commit(app, new OrderShipped("order-1"));

        HandledMessages.Skip(2).ShouldBe([new OrderPlaced("order-1"), new OrderShipped("order-1")]);
        (await CheckpointOf(app, name)).ShouldBe(handled.Last().GlobalPosition);
    }

    [Fact]
    public async Task ResetToTheBeginningReprocessesEverything()
    {
        var schema = OutboxTestApp.NewSchema();
        await using (var first = await StartApp(schema, processors: Recording()))
            await Commit(first, Orders(10));

        await using (var admin = await StartApp(schema))
            await Reset(admin);

        await using var restarted = await StartApp(schema, processors: Recording());

        HandledMessages.Skip(10).ShouldBe(Orders(10));
    }

    [Fact]
    public async Task ResetToAPositionReprocessesAfterIt()
    {
        await using var app = await StartApp(processors: Recording());
        await Commit(app, Orders(10));
        var fifth = handled.ElementAt(4).GlobalPosition;

        await Reset(app, fifth);

        HandledMessages.Skip(10).ShouldBe(Orders(5, from: 6));
    }

    [Fact]
    public async Task ResetWhileRunningIsPickedUp()
    {
        await using var app = await StartApp(processors: Recording());
        await Commit(app, Orders(3));

        await Reset(app);

        HandledMessages.Skip(3).ShouldBe(Orders(3));
    }

    [Fact]
    public async Task ResetKeepsDeadLetters()
    {
        await using var app = await StartApp(processors: Recording(handle: message =>
            message.Envelope.Message is OrderShipped
                ? throw new UnreadableMessageException(nameof(OrderShipped), "broken")
                : Task.CompletedTask));
        await Commit(app, new OrderShipped("order-1"), new OrderPlaced("order-1"));
        var deadLetter = (await app.DeadLetters()).ShouldHaveSingleItem();

        await Reset(app);

        handled.Count.ShouldBe(2);
        (await app.DeadLetters()).ShouldContain(each => each.MessageId == deadLetter.MessageId);
        (await app.DeadLetters()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task ForwarderPublishesEachMessageOnce()
    {
        await using var app = await StartApp(processors: OutboxProcessor.Forwarder(name, typeof(OrderPlaced)));

        await Commit(app, new OrderPlaced("order-1"));

        app.Received.ShouldHaveSingleItem().Message.ShouldBe(new OrderPlaced("order-1"));
        (await CheckpointOf(app, name)).ShouldBe((await app.Rows()).Single().GlobalPosition);
    }

    [Fact]
    public async Task ForwarderKeepsTheCheckpointWhenTheBusFails()
    {
        await using var app = await StartApp(processors: OutboxProcessor.Forwarder(name, typeof(OrderPlaced)));
        var attempts = 0;
        var failing = true;
        app.OnPublish = _ =>
        {
            Interlocked.Increment(ref attempts);
            return Volatile.Read(ref failing) ? throw new TimeoutException("broker is down") : Task.CompletedTask;
        };

        await Commit(app, new OrderPlaced("order-1"));
        attempts.ShouldBeGreaterThanOrEqualTo(3);
        (await CheckpointOf(app, name)).ShouldBe(0);

        await app.Step(_ =>
        {
            Volatile.Write(ref failing, false);
            return Task.CompletedTask;
        });
        await app.CaughtUp();

        app.Received.ShouldHaveSingleItem();
        (await CheckpointOf(app, name)).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task ForwarderRepublishesWithTheSameMessageId()
    {
        await using var app = await StartApp(processors: OutboxProcessor.Forwarder(name, typeof(OrderPlaced)));
        await FailFirstCheckpointStore(app);

        await Commit(app, new OrderPlaced("order-1"));

        app.Received.Count.ShouldBe(2);
        app.Received.Select(each => each.Metadata.MessageId).Distinct().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task OnlyOneInstanceOwnsAProcessor()
    {
        var schema = OutboxTestApp.NewSchema();
        var clock = OutboxTestApp.NewClock();
        await using var first = await StartApp(schema, clock: clock, processors: Recording(instance: "first"));
        await using var second = await StartApp(schema, clock: clock, processors: Recording(instance: "second"));

        await Commit(first, Orders(3));
        await second.CaughtUp();

        handled.Count.ShouldBe(3);
        handled.Select(each => each.Instance).Distinct().ShouldHaveSingleItem();
        (await ProcessorRow(first, name))!.Value.Status.ShouldBe("running");
    }

    [Fact]
    public async Task GracefulStopHandsOverOwnership()
    {
        var schema = OutboxTestApp.NewSchema();
        var clock = OutboxTestApp.NewClock();
        var first = await StartApp(schema, clock: clock, processors: Recording(instance: "first"));
        await using var second = await StartApp(schema, clock: clock, processors: Recording(instance: "second"));
        await Commit(first, Orders(1));

        await first.DisposeAsync();
        await Commit(second, Orders(1, from: 2));

        handled.Count.ShouldBe(2);
        handled.Last().ShouldBe(handled.Last() with { Instance = "second", Message = new OrderPlaced("order-2") });
    }

    [Fact]
    public async Task StaleOwnerIsTakenOverAfterTheLockTimeout()
    {
        var schema = OutboxTestApp.NewSchema();
        var clock = OutboxTestApp.NewClock();
        await using (var setup = await StartApp(schema, clock: clock))
        {
            await Commit(setup, Orders(1));
            var first = (await setup.Rows()).Single();
            await ClaimedByACrashedInstance(setup, first.TransactionId, first.GlobalPosition);
            await Commit(setup, Orders(1, from: 2));
        }
        await using var survivor = await StartApp(schema,
            options => options.LockTimeout = TimeSpan.FromMinutes(1), clock, Recording(instance: "survivor"));

        await survivor.Passes(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));

        HandledMessages.ShouldBe([new OrderPlaced("order-2")]);
    }

    [Fact]
    public async Task StaleOwnerBlocksBeforeTheLockTimeout()
    {
        var schema = OutboxTestApp.NewSchema();
        var clock = OutboxTestApp.NewClock();
        await using (var setup = await StartApp(schema, clock: clock))
        {
            await ClaimedByACrashedInstance(setup, 0, 0);
            await Commit(setup, Orders(1));
        }
        await using var survivor = await StartApp(schema,
            options => options.LockTimeout = TimeSpan.FromMinutes(1), clock, Recording(instance: "survivor"));

        await survivor.Passes(TimeSpan.FromSeconds(59));

        handled.ShouldBeEmpty();
    }

    [Fact]
    public async Task CrashedInstanceRestartingWithTheSameIdTakesItsProcessorBackAtOnce()
    {
        var schema = OutboxTestApp.NewSchema();
        var clock = OutboxTestApp.NewClock();
        await using (var setup = await StartApp(schema, clock: clock))
        {
            await ClaimedByACrashedInstance(setup, 0, 0);
            await Commit(setup, Orders(1));
        }
        await using var restarted = await StartApp(schema, options =>
        {
            options.InstanceId = "crashed";
            options.LockTimeout = TimeSpan.FromMinutes(1);
        }, clock, Recording(instance: "restarted"));

        await restarted.CaughtUp();

        HandledMessages.ShouldBe([new OrderPlaced("order-1")]);
    }

    [Fact]
    public async Task OwnerTakenOverWhileHandlingRollsBackAndLeavesTheCheckpointToTheNewOwner()
    {
        OutboxTestApp? running = null;
        await using var app = running = await StartApp(processors: Recording(handle: async message =>
        {
            await WritesReadModel(running!.Schema)(message);
            await using var command = running.DataSource.CreateCommand(
                $"update \"{running.Schema}\".processors set instance_id = 'new-owner', last_updated = $1 where processor_id = $2");
            command.Parameters.Add(new NpgsqlParameter { Value = running.Clock.GetUtcNow() });
            command.Parameters.Add(new NpgsqlParameter { Value = name });
            await command.ExecuteNonQueryAsync();
        }));

        await Commit(app, new OrderPlaced("order-1"));
        await app.Passes(TimeSpan.FromSeconds(1));

        (await app.Orders()).ShouldBeEmpty();
        (await ProcessorRow(app, name)).ShouldBe((0UL, 0L, "running", "new-owner"));
    }

    [Fact]
    public async Task ClaimWaitsForTheLockOfItsSchemaAndProcessorName()
    {
        var schema = OutboxTestApp.NewSchema();
        await using var connection = await postgres.DataSource.OpenConnectionAsync(ct);
        await using var claiming = await connection.BeginTransactionAsync(ct);
        await using (var command = new NpgsqlCommand("select pg_advisory_xact_lock(hashtext($1))", connection,
                         claiming))
        {
            command.Parameters.Add(new NpgsqlParameter { Value = $"{schema}.{name}" });
            await command.ExecuteNonQueryAsync(ct);
        }
        await using var app = await StartApp(schema, processors: Recording());
        await Commit(app, Orders(1));

        handled.ShouldBeEmpty();

        await claiming.RollbackAsync(ct);
        await app.Passes(TimeSpan.FromSeconds(1));

        HandledMessages.ShouldBe([new OrderPlaced("order-1")]);
    }

    private async Task ClaimedByACrashedInstance(OutboxTestApp app, ulong transactionId, long globalPosition)
    {
        await using var command = app.DataSource.CreateCommand(
            $"""
             insert into "{app.Schema}".processors(processor_id, status, instance_id, last_transaction_id, last_global_position, last_updated)
             values ($1, 'running', 'crashed', $2, $3, $4)
             """);
        command.Parameters.Add(new NpgsqlParameter { Value = name });
        command.Parameters.Add(new NpgsqlParameter
        { Value = transactionId, NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Xid8 });
        command.Parameters.Add(new NpgsqlParameter { Value = globalPosition });
        command.Parameters.Add(new NpgsqlParameter { Value = app.Clock.GetUtcNow() });
        await command.ExecuteNonQueryAsync(ct);
    }

    [Fact]
    public async Task TransientFailureIsRetried()
    {
        var attempts = 0;
        await using var app = await StartApp(processors: Recording(handle: _ =>
            Interlocked.Increment(ref attempts) == 1 ? throw new TimeoutException("hiccup") : Task.CompletedTask));

        await Commit(app, new OrderPlaced("order-1"));

        handled.ShouldHaveSingleItem();
        attempts.ShouldBe(2);
        app.Logs.Errors.ShouldHaveSingleItem().Message
            .ShouldContain($"Processor '{name}' failed; it continues from its checkpoint");
    }

    [Fact]
    public async Task PermanentFailureIsDeadLetteredAfterThreeAttempts()
    {
        using var measurements = new RecordedMeasurements();
        var attempts = 0;
        await using var app = await StartApp(processors: Recording(handle: message =>
        {
            if (message.Envelope.Message is not OrderShipped)
                return Task.CompletedTask;
            Interlocked.Increment(ref attempts);
            throw new UnreadableMessageException(nameof(OrderShipped), "broken");
        }));

        await Commit(app, new OrderShipped("order-1"), new OrderPlaced("order-1"));

        attempts.ShouldBe(3);
        var deadLetter = (await app.DeadLetters()).ShouldHaveSingleItem();
        deadLetter.Processor.ShouldBe(name);
        deadLetter.Reason.ShouldContain("broken");
        var position = (await app.Rows()).First().GlobalPosition;
        app.Logs.Errors.ShouldContain(log => log.Message ==
            $"Processor '{name}' dead-lettered the message at {position} after 3 attempts; it goes on with the next one");
        measurements.Of(DeadLetterCount.Name).ShouldContain(measurement =>
            Equals(measurement.Tags["messaging.destination.name"], name));
        handled.ShouldHaveSingleItem().Message.ShouldBe(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task StoppingWhileAHandlerFailsDoesntDeadLetterTheMessage()
    {
        using var measurements = new RecordedMeasurements();
        var handling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var app = await StartApp(processors: new OutboxProcessor(name, [typeof(OrderPlaced)], async (_, token) =>
        {
            handling.TrySetResult();
            await Task.Delay(Timeout.Infinite, token).ContinueWith(_ => { }, TaskScheduler.Default);
            throw new UnreadableMessageException(nameof(OrderPlaced), "unreadable while stopping");
        }));
        await using (var scope = app.Services.CreateAsyncScope())
        await using (var connection = await app.DataSource.OpenConnectionAsync(ct))
        await using (var transaction = await connection.BeginTransactionAsync(ct))
        {
            var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();
            outbox.Publish(new OrderPlaced("order-1"), "order-1");
            await outbox.Store(connection, transaction, ct);
            await transaction.CommitAsync(ct);
        }
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        await handling.Task.WaitAsync(ct);

        await app.DisposeAsync();

        app.Logs.Errors.ShouldBeEmpty();
        measurements.Of(DeadLetterCount.Name).ShouldNotContain(measurement =>
            Equals(measurement.Tags["messaging.destination.name"], name));
        (await app.DeadLetters()).ShouldBeEmpty();
        (await CheckpointOf(app, name)).ShouldBe(0);
    }

    [Fact]
    public async Task OtherFailuresMarkTheProcessorFailed()
    {
        using var measurements = new RecordedMeasurements();
        var attempts = 0;
        await using var app = await StartApp(processors: Recording(handle: _ =>
        {
            Interlocked.Increment(ref attempts);
            throw new InvalidOperationException("keeps failing");
        }));

        await Commit(app, new OrderPlaced("order-1"));

        attempts.ShouldBeGreaterThanOrEqualTo(3);
        app.Logs.Errors.ShouldContain(log =>
            log.Message == $"Processor '{name}' is failed after 3 attempts; it keeps retrying the message");
        FailedGauge(measurements).ShouldBe(1);
        (await app.DeadLetters()).ShouldBeEmpty();
    }

    [Fact]
    public async Task SuccessClearsTheFailedGauge()
    {
        using var measurements = new RecordedMeasurements();
        var failing = true;
        await using var app = await StartApp(processors: Recording(handle: _ =>
            Volatile.Read(ref failing) ? throw new InvalidOperationException("fails for a while") : Task.CompletedTask));
        await Commit(app, new OrderPlaced("order-1"));

        await app.Step(_ =>
        {
            Volatile.Write(ref failing, false);
            return Task.CompletedTask;
        });
        await app.CaughtUp();

        handled.ShouldHaveSingleItem();
        measurements.Of("eventdriven.subscription.failed")
            .Count(each => Equals(each.Tags["eventdriven.subscription.name"], name)).ShouldBe(2);
        FailedGauge(measurements).ShouldBe(0);
    }

    private double FailedGauge(RecordedMeasurements measurements) =>
        measurements.Of("eventdriven.subscription.failed")
            .Where(each => Equals(each.Tags["eventdriven.subscription.name"], name))
            .Sum(each => each.Value);

    [Fact]
    public async Task FailedProcessorDoesntBlockOthers()
    {
        await using var app = await StartApp(processors:
        [
            Recording("failing", handle: _ => throw new InvalidOperationException("keeps failing")),
            Recording("healthy")
        ]);

        await Commit(app, Orders(2));

        HandledBy("healthy").Count.ShouldBe(2);
        HandledBy("failing").ShouldBeEmpty();
    }

    [Fact]
    public async Task HandlingRecordsTheLag()
    {
        using var measurements = new RecordedMeasurements();
        await using var app = await StartApp(processors: Recording());

        await Commit(app, new OrderPlaced("order-1"));

        measurements.Of("eventdriven.subscription.lag")
            .ShouldContain(each => Equals(each.Tags["eventdriven.subscription.name"], name) && each.Value >= 0);
    }

    [Fact]
    public async Task ConsumerWithNoMessagesDoesNothing()
    {
        await using var app = await StartApp(processors: Recording());

        await app.CaughtUp();

        (await CheckpointOf(app, name)).ShouldBe(0);
        handled.ShouldBeEmpty();
        app.Logs.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task BatchBoundaryKeepsOrder()
    {
        await using var app = await StartApp(processors: Recording());

        await Commit(app, Orders(150));

        HandledMessages.ShouldBe(Orders(150));
    }
}
