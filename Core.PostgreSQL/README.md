# Core.PostgreSQL: two outbox styles on one table

This project shows two ways to build a transactional outbox with plain [Npgsql](https://www.npgsql.org/). Both store messages in the same `messages` table, in the same transaction as the business data. They differ in what happens after the commit:

- **Offset-based**: rows stay in the table. Processors read them in commit order and keep a checkpoint, as the PostgreSQL event store in the JVM e-commerce sample does. You get a global order and replays, but you need a long-running poller.
- **Publish-and-delete**: the code that stored the messages publishes them right after the commit and deletes the rows once they are sent. A sweep picks up the rows left behind. There is no order guarantee and no checkpoint, but nothing has to run between requests except an occasional sweep, so it fits serverless hosting. Wolverine with Marten works this way.

[Core.EntityFramework](../Core.EntityFramework/Outbox/OutboxInterceptor.cs) and [Core.Marten](../Core.Marten/Outbox/OutboxSessionFactory.cs) plug both styles into plain `DbContext.SaveChangesAsync` and Marten `SaveChangesAsync`.

## Running the tests

You need the .NET 10 SDK and Docker. The tests use the PostgreSQL fixture from [Core.Testing](../Core.Testing/Fixtures), which reuses the `postgres` service from the root [docker-compose.yml](../docker-compose.yml) when it runs, or starts a Testcontainers instance.

From the repository root:

```shell
docker compose --profile postgres up -d
dotnet test --project Core.PostgreSQL.Tests/Core.PostgreSQL.Tests.csproj
dotnet test --project Core.EntityFramework.Tests/Core.EntityFramework.Tests.csproj
dotnet test --project Core.Marten.Tests/Core.Marten.Tests.csproj
```

## The tables

[OutboxTable](./OutboxTable.cs) creates them in a schema of your choice:

- `messages`: `stream_id`, `global_position` (from a sequence), `transaction_id` (`xid8`, defaults to `pg_current_xact_id()`), `message_id`, `message_type`, `message_data` and `message_metadata` (both `jsonb`), `created`.
- `dead_letters`: the same message columns, plus the `processor` that gave up on it, the `reason` and when it was dead-lettered.
- `processors`: only for the offset-based style. One row per processor holds its checkpoint (`last_transaction_id`, `last_global_position`) and its owner (`instance_id`, `status`, `last_updated`).

The metadata holds the correlation id, the causation id and the trace context, so the consumer continues the trace of the request that stored the message.

By default each style creates its schema on start. To create it with Entity Framework migrations instead, set `CreateSchema = false` and call `CreateOutbox` in a migration, as [the test migration](../Core.EntityFramework.Tests/Migrations/20261209000000_Outbox.cs) does:

```csharp
protected override void Up(MigrationBuilder migrationBuilder)
{
    migrationBuilder.CreateOutbox(PublishAndDeleteSchema, withProcessors: false);
    migrationBuilder.CreateOutbox(OffsetBasedSchema, withProcessors: true);
}
```

`OutboxTable.CreateScript(withProcessors)` returns the same SQL for other migration tools.

## Storing messages

Both styles store messages the same way. `PostgreSQLOutbox` is scoped. `Publish` only keeps the message in memory; `Store` inserts it on your connection and transaction. From [PublishAndDeleteOutboxTests](../Core.PostgreSQL.Tests/PublishAndDeleteOutboxTests.cs):

```csharp
await using var scope = app.Services.CreateAsyncScope();
var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();

await using var connection = await app.DataSource.OpenConnectionAsync(ct);
await using var transaction = await connection.BeginTransactionAsync(ct);

await OutboxTestApp.InsertOrder(connection, transaction, app.Schema, orderId);
foreach (var message in messages)
    outbox.Publish(message, streamId);
await outbox.Store(connection, transaction, ct);

await transaction.CommitAsync(ct);

await outbox.PublishStored(ct);
```

`PublishStored` sends the messages in the publish-and-delete style. In the offset-based style it does nothing, because the processors read the rows.

## Offset-based outbox

Register it and add processors:

```csharp
services.AddOffsetBasedOutbox(options =>
{
    options.Schema = appSchema;
    options.PollInterval = TimeSpan.FromMilliseconds(20);
    options.RetryInterval = TimeSpan.FromMilliseconds(20);
});
services.AddOutboxProcessor(processor);
```

The words come from [Emmett](https://event-driven.io/en/consumers_processors_in_emmett/): the **consumer** ([OffsetBasedConsumer](./OffsetBased/OffsetBasedConsumer.cs)) is the hosted service that polls, and each **processor** handles messages and keeps its own checkpoint. A processor gets the message, the connection and the transaction it runs in, so its changes commit together with its checkpoint. From [MartenOutboxTests](../Core.Marten.Tests/MartenOutboxTests.cs):

```csharp
var processor = new OutboxProcessor("order-summaries", [typeof(OrderPlaced)], async (message, token) =>
{
    var store = message.Services.GetRequiredService<IDocumentStore>();
    await using var session = store.LightweightSession(SessionOptions.ForTransaction(message.Transaction));
    var placed = (OrderPlaced)message.Envelope.Message;
    session.Store(new Order(placed.OrderId, "summarised"));
    await session.SaveChangesAsync(token);
});
```

With Entity Framework, from [DbContextOutboxTests](../Core.EntityFramework.Tests/DbContextOutboxTests.cs):

```csharp
await using var dbContext = new TestDbContext(
    new DbContextOptionsBuilder<TestDbContext>().UseNpgsql(message.Connection).Options);
await dbContext.Database.UseTransactionAsync(message.Transaction, token);
dbContext.ShoppingCarts.Add(new ShoppingCart { Id = opened.CartId, ClientId = Guid.CreateVersion7() });
await dbContext.SaveChangesAsync(token);
```

Two ready processors cover the usual cases. `OutboxProcessor.Forwarder(name, types)` publishes each message to the `IMessageBus`, and `OutboxProcessor.MessageHandlers(name, types)` calls the app's message handlers.

### Reading in commit order

A sequence gives positions in the order transactions take them, not the order they commit. A transaction that took position 10 can commit after one that took 11. A reader that already moved past 11 would skip 10 forever. The poll query reads by transaction id and only up to the oldest transaction that is still running:

```sql
select stream_id, message_id, message_type, message_data::text, message_metadata::text,
       transaction_id, global_position, created
from messages
where (transaction_id, global_position) > (@after_transaction_id, @after_global_position)
  and transaction_id < pg_snapshot_xmin(pg_current_snapshot())
order by transaction_id, global_position
limit @batch_size
```

[Ordering in the Postgres outbox](https://event-driven.io/en/ordering_in_postgres_outbox/) explains why this works and what it costs: one long transaction holds back all readers until it ends.

### Checkpoints and ownership

Each processor stores its checkpoint in the same transaction as its handler, so a message is either handled and checkpointed, or neither ([Checkpointing the message processing](https://event-driven.io/en/checkpointing_message_processing/)).

Only one instance runs a processor at a time. An instance claims the processor row under a transaction-scoped advisory lock named `<schema>.<processor>`, so processors with the same name in different schemas don't block each other. Every poll refreshes `last_updated` and reads back the stored checkpoint. If an instance stops sending this heartbeat for longer than `LockTimeout` (5 minutes by default), another instance takes the processor over. The checkpoint update also checks the owner and the previous checkpoint, so an instance that lost the processor cannot overwrite it. A graceful stop releases the row.

### Failures

A failing handler is retried with Polly, with exponential back-off from `RetryInterval`. Both styles decide what goes to `dead_letters` with the same `RetryPolicy`. For processors, the default sends a message that cannot be read, or that fails with a permanent PostgreSQL error, to `dead_letters` after three attempts, and the processor goes on with the next one. Any other error marks the processor as failed and it keeps retrying the same message, because skipping it would break the order. To change the rules, set `OffsetBasedOutboxOptions.RetryPolicy`.

### Starting at the end and resetting

By default a processor starts at the beginning of the table. `ProcessorStart.End` makes a processor that has no checkpoint yet skip the messages that are already there.

`OutboxProcessors.Reset` moves a processor back to the beginning, or to just before a global position. The running owner picks the change up on its next heartbeat:

```csharp
await app.Services.GetRequiredService<OutboxProcessors>().Reset(name, fifth, ct);
```

Rows are never deleted, so the table grows. Partitioning or archiving old rows is left to you. To rebuild a read model without downtime, see [Rebuilding event-driven read models](https://event-driven.io/en/rebuilding_event_driven_read_models/).

## Publish-and-delete outbox

Register it:

```csharp
services.AddPublishAndDeleteOutbox(options =>
{
    options.Schema = schema;
    options.RetryPolicy = new RetryPolicy().DeadLetter<UnreadableMessageException>(afterAttempts: 3);
});
```

After the commit, `PublishStored` sends each message that still has a row, then deletes the rows of all sent messages in one statement (`where message_id = any(@message_ids)`), as Wolverine does after the broker acknowledges a batch. A rolled-back transaction leaves no rows, so its messages are never sent. A failed send is retried at once, three times by default. Then the row stays for the sweep. Only exceptions you list with `RetryPolicy.DeadLetter<T>` go to `dead_letters`.

### The sweep

[OutboxSweep](./PublishAndDelete/OutboxSweep.cs) publishes rows older than `GracePeriod` (1 minute by default) and deletes the sent ones in one statement, in the same transaction that read them. The grace period keeps the sweep away from rows the request is still publishing. Run it from a timer function in serverless hosting, or register the hosted loop, which sweeps every `SweepInterval` (5 seconds by default):

```csharp
services.AddOutboxSweepService();
```

`SweepLocking` decides what stops two sweeps from sending the same row:

- `RowLocks` (default): `for update skip locked`, so parallel sweeps take different rows. It works behind PgBouncer and RDS Proxy, because the locks live in the sweep's transaction.
- `SingleSweep`: a transaction-scoped advisory lock lets one sweep run at a time; the others return at once.
- `None`: no locking, for a single sweeper.

Messages from the sweep can arrive after newer ones, and a message can be sent twice if the process dies between the sends and the delete. Consumers must be idempotent, as with any outbox ([Outbox, Inbox patterns and delivery guarantees explained](https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/)).

## Time and catching up in tests

Both styles read the time from the registered `TimeProvider`. The grace period, the lock timeout, the poll and sweep intervals and the retry back-off all use it. A test registers a `FakeTimeProvider` and moves it instead of waiting.

`OutboxProcessors.CaughtUp(ct)` wakes the processors and returns once each processor this instance owns has handled every message committed before the call. A processor that keeps failing, or that waits behind a transaction still writing to the outbox, counts as caught up too, because it can't get further. `OutboxSweepService.CaughtUp(ct)` runs one sweep and returns when it ends. The tests register both as an [Ogooreck](https://github.com/oskardudycz/Ogooreck) catch-up in [OutboxPlugin](../Core.Testing/Messaging/OutboxPlugin.cs), so each step waits for the outbox and no test sleeps:

```csharp
registration.Services(services => services.AddSingleton<TimeProvider>(clock));
registration.CatchUp(ct => Task.WhenAll(
    registration.AppServices.GetService<OutboxProcessors>()?.CaughtUp(ct) ?? Task.CompletedTask,
    registration.AppServices.GetService<OutboxSweepService>()?.CaughtUp(ct) ?? Task.CompletedTask
));
```

A stale owner is taken over once the fake clock passes the lock timeout, from [OffsetBasedOutboxTests](../Core.PostgreSQL.Tests/OffsetBasedOutboxTests.cs):

```csharp
await using var survivor = await StartApp(schema,
    options => options.LockTimeout = TimeSpan.FromMinutes(1), clock, Recording(instance: "survivor"));

await survivor.Passes(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));

HandledMessages.ShouldBe([new OrderPlaced("order-2")]);
```

## Entity Framework and Marten

The app publishes with `PostgreSQLOutbox` and saves as usual: plain `SaveChangesAsync` stores the messages in the same transaction as the changes, and with publish-and-delete publishes them after the commit.

For Entity Framework, register `AddDbContextOutbox()` and add the [OutboxInterceptor](../Core.EntityFramework/Outbox/OutboxInterceptor.cs) with `UseOutbox(sp)`. From [DbContextOutboxTests](../Core.EntityFramework.Tests/DbContextOutboxTests.cs):

```csharp
services
    .AddDbContext<TestDbContext>((sp, options) => options.UseNpgsql(dataSource).UseOutbox(sp))
    .AddDbContextOutbox();
```

```csharp
var dbContext = scope.ServiceProvider.GetRequiredService<TestDbContext>();
var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();

dbContext.ShoppingCarts.Add(new ShoppingCart { Id = id, ClientId = Guid.CreateVersion7() });
outbox.Publish(new CartOpened(id), id.ToString());

await dbContext.SaveChangesAsync(ct);
```

The interceptor starts a transaction when the app has none, inserts the message rows after the changes, and commits. If the app has started its own transaction, the rows go into it, and the messages are published when the app commits it; a rollback drops them with the changes. Synchronous `SaveChanges` throws while the outbox has messages, because publishing needs async I/O; it never drops them silently.

For Marten, call `UseOutbox()` after `AddMarten`. It opens sessions with [OutboxSessionFactory](../Core.Marten/Outbox/OutboxSessionFactory.cs), whose session listener queues the message inserts into the `SaveChangesAsync` batch, so they commit with the documents, and publishes after the commit. From [MartenOutboxTests](../Core.Marten.Tests/MartenOutboxTests.cs):

```csharp
services.AddMarten(options => { /* ... */ }).UseOutbox();
```

```csharp
var session = scope.ServiceProvider.GetRequiredService<IDocumentSession>();
var outbox = scope.ServiceProvider.GetRequiredService<PostgreSQLOutbox>();

session.Insert(new Order(orderId, "placed"));
outbox.Publish(new OrderPlaced(orderId), orderId);

await session.SaveChangesAsync(ct);
```

## How other libraries do it

- **Wolverine with Marten** is closest to publish-and-delete. `SaveChangesAsync` writes the outgoing messages to `wolverine_outgoing_envelopes` with the documents. After the commit, the same process sends them and deletes each row when the broker acknowledges it. Each row has the owner node's id. When a node dies, another node releases its rows and its durability agent sends them. There is no global order. `DurabilityMode.Serverless` turns the background agents off and sends during the request.
- **MassTransit** (Entity Framework bus outbox) groups the messages of one save under an `OutboxState` row. A hosted delivery service locks one state row with `for update skip locked`, sends its messages in sequence order, then deletes them. Order holds only inside one save.
- **NServiceBus** (SQL persistence) stores all outgoing messages of one handled message as one `jsonb` row keyed by the incoming message id. It sends them after the commit and marks the row as dispatched. There is no poller: if the process dies, the broker redelivers the incoming message and the endpoint sends the stored messages then. The row also deduplicates the incoming message. A cleanup deletes old dispatched rows.

None of them gives a global order across transactions. If you need it, use the offset-based style.
