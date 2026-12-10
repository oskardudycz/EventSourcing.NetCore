# Core.PostgreSQL: two outbox styles on one table structure

Revision: 5

## Problem Statement

Oskar wants the repository to show, in plain .NET code on Npgsql, how an application stores its data and the messages about it in one PostgreSQL transaction and gets those messages out reliably. Today the .NET samples get this only from Marten: the event store is the outbox, and the async daemon reads it. Nothing in the repository shows how an outbox works underneath, or how it can be plugged into EF Core or Marten when the app stores documents or entities, not events.

Two styles are common and they make opposite trade-offs:

- **Offset-based (Emmett and the JVM e-commerce PostgreSQL store).** Messages stay in a log. A consumer reads the log in commit order and hands each message to processors. Each processor keeps its own checkpoint. It gives global ordering and replay, but needs a process that keeps polling.
- **Publish-and-delete (Wolverine with Marten).** The code that commits sends the messages right after the commit and deletes their rows once the bus accepts them. Only rows left behind by a crash need a sweep, which can run anywhere, in any order. It suits serverless hosting, but gives no ordering guarantee.

The goal is a `Core.PostgreSQL` project that implements both styles on the same table structure, adapters that let EF Core and Marten store messages in their own transaction, and tests written as usage samples. A README explains both styles, how Wolverine, MassTransit and NServiceBus do it, and links Oskar's articles.

## Solution

`Core.PostgreSQL` references only Npgsql and the root `Core` project. It uses Emmett's terms: a **consumer** reads messages from the database and hands them to **processors**; a processor does something with them (updates a read model, forwards to the bus) and owns its checkpoint.

**One table structure, two ways to use it.** Both styles write messages to a table with the same columns. Each message carries a stream id: the id of the entity the message is about, or a random id when there is none. There is no `streams` table and no version check. An app uses one style per database schema; the two styles never share a table.

```text
messages table (same columns in both styles)
  stream_id | global_position | transaction_id | message_id | message_type | message_data | message_metadata | created

Offset-based                                   Publish-and-delete
------------                                   ------------------
app tx: insert data + insert messages          app tx: insert data + insert messages
commit                                         commit
                                               after commit: publish to IMessageBus, delete rows
                                                 (retry policy in memory)
consumer polls in commit order                 sweep (timer, cron or hosted service):
  (transaction_id, global_position)              rows older than grace period, sweep lock,
  -> processor A (checkpoint A)                  publish, delete; retry policy, dead letter
  -> processor B (checkpoint B)
rows are never deleted                         rows are deleted once published
processors table: checkpoint + ownership       no processors table
```

**Offset-based outbox.** The app stores messages in its transaction. A consumer polls the messages table every poll interval, in batches, reading only rows of transactions older than the oldest running one (`pg_snapshot_xmin(pg_current_snapshot())`), ordered by transaction id and then global position. So it never skips a transaction that commits late. It starts from the earliest checkpoint of its processors, and each processor skips what it already handled. A processor without a checkpoint starts at the beginning of the log by default, or at its end when configured so. Resetting a processor's checkpoint, to the beginning or to a position, makes it process the log again, which is how a read model is rebuilt. Each processor runs its handler and stores its checkpoint in one transaction; the handler gets that connection and transaction, so an EF Core or Marten projection writes its read model atomically with the checkpoint. A processor owns its row in the processors table the way Emmett does: only one instance runs it, and another instance takes over when the owner stops or its row goes stale. A failing processor retries, dead-letters or stays failed by the same rules as the e-commerce `MartenEventPublisher`, and does not block the other processors. A forwarder processor publishes to `IMessageBus`; Core provides one that forwards every message it handles.

**Publish-and-delete outbox.** The app stores messages in its transaction. Right after the commit, the same code publishes them to `IMessageBus` and deletes their rows. If the send fails, it logs the failure and leaves the rows. A sweep publishes leftover rows: rows older than a grace period, so it doesn't take rows the after-commit publish is still sending, deleted once published. An option picks how sweeps that run at the same time are kept apart: row locks with `for update skip locked` (the default, as MassTransit does, so several sweeps share the work and it works behind connection poolers), one sweep at a time through an advisory lock (as Wolverine runs recovery on one node only), or none (overlapping sweeps can publish the same row). The after-commit publish never locks rows. A retry policy decides, by attempt count and error, what happens to a message that keeps failing. As in Wolverine, attempts are counted in memory within one publish or sweep run, so this works even when every sweep runs in a new process. By default a run tries a message 3 times and then leaves its row for the next sweep, so a broker outage loses nothing. Only a rule for a given error, such as "after 3 attempts with this exception, dead-letter", moves a message to the dead-letter table, as Wolverine's sending failure policies do. The sweep is one method, so a timer-triggered function or a cron job can call it; an optional hosted service calls it on an interval for apps that keep running. There is no ordering guarantee.

**EF Core and Marten.** Both styles share the caller's connection and transaction:

- With plain Npgsql, the app passes its `NpgsqlConnection` and `NpgsqlTransaction` when it stores messages, and, for publish-and-delete, asks for them to be published after its commit.
- With EF Core, the app uses a `DbContextOutbox<TDbContext>` from `Core.EntityFramework`, shaped like Wolverine's `IDbContextOutbox<TDbContext>`: it adds entities to `outbox.DbContext`, adds messages with `outbox.Publish(...)`, then calls `outbox.SaveChangesAndPublish()`. That saves the entities and inserts the message rows with SQL in the same transaction, and with publish-and-delete publishes them after the commit.
- With Marten, the app uses a `MartenOutbox` from `Core.Marten` with the same shape around its session. Messages are queued into the session's unit of work, so they are written in the same batch and transaction as the documents, and with publish-and-delete published after the commit.

**Tests as samples.** Each scenario reads as a usage example: the app stores its own data with messages, commits, and the test checks what reached the bus, what the processors handled and what is left in the tables. The same scenarios run with plain Npgsql, with EF Core and with Marten.

## Acceptance criteria

Terms used below: *the app* is code that uses Core.PostgreSQL through its DI registration; *the bus* is Core's `InMemoryMessageBus` with a handler that records the messages it receives; *a schema* is a PostgreSQL schema created for one test class.

### Schema

1. The app starts with an outbox style registered for a schema, so that the tables it needs exist without migrations.
   1.1. GIVEN an empty schema WHEN the app registers the offset-based outbox and starts THEN the schema has the messages table, the processors table and the dead-letter table, and the global position sequence.
   1.2. GIVEN an empty schema WHEN the app registers the publish-and-delete outbox and starts THEN the schema has the messages table and the dead-letter table, and no processors table.
   1.3. GIVEN the tables already exist WHEN the app starts again THEN start succeeds and no stored row changes.
   1.4. GIVEN both styles' messages tables WHEN a developer compares their columns THEN they have the same names and types.

### Storing messages with data (both styles)

2. The app stores its own data and messages in one transaction, so that either both are stored or neither is.
   2.1. GIVEN an open connection and transaction WHEN the app inserts its own row, stores two messages for entity `order-1` and commits THEN both messages are in the messages table with stream id `order-1`, consecutive global positions, the same transaction id and their type names.
   2.2. GIVEN an open connection and transaction WHEN the app inserts its own row, stores a message and rolls back THEN neither its row nor the message is stored, AND nothing reaches the bus.
   2.3. GIVEN a message stored without an entity id WHEN the transaction commits THEN its row has a random stream id, different from that of any other message stored without one.
   2.4. GIVEN a message context with a correlation id, causation id, customer id and an active trace WHEN the app stores a message THEN the row's metadata holds those values, AND the bus receives the message with the same correlation id and the trace continues from the one that stored it.
   2.5. GIVEN a message type mapped to a type name WHEN the app stores it THEN the row's message type is that name and its data is the message serialized with Core's `MessageSerializer`.

### Offset-based: consumer and processors

3. A processor handles stored messages in commit order, so that it sees them in the order their transactions committed.
   3.1. GIVEN a registered processor WHEN the app commits three messages in one transaction THEN the processor handles them in global position order.
   3.2. GIVEN two transactions where the one that took the lower global position commits last WHEN the consumer polls between the commits THEN the processor handles nothing until both commit, AND then handles the message of the transaction that started first before the other one.
   3.3. GIVEN a transaction that took global positions and rolled back WHEN later messages are committed THEN the processor handles the later messages despite the gap.
   3.4. GIVEN a processor that handles only `OrderPlaced` WHEN the app commits 250 messages of other types and then one `OrderPlaced` THEN the processor handles that `OrderPlaced`, AND its checkpoint is at or past it.
   3.5. GIVEN two processors on one consumer WHEN the app commits a message THEN each processor handles it once, AND each has its own checkpoint.

4. A processor continues from its checkpoint, so that a restart doesn't handle messages again.
   4.1. GIVEN a processor that handled five messages WHEN the app restarts THEN the processor handles only messages committed after them.
   4.2. GIVEN two processors where one is behind WHEN the consumer starts THEN it reads from the earlier checkpoint, AND the processor that is ahead handles none of the messages it already handled.
   4.3. GIVEN a new processor added to an app whose log already has messages WHEN the app starts THEN the processor handles all messages from the beginning of the log.
   4.4. GIVEN a new processor configured to start at the end WHEN the app starts on a log that already has messages THEN the processor handles none of them, AND handles messages committed after it started.
   4.5. GIVEN a processor configured to start at the end that has a stored checkpoint WHEN the app restarts THEN it continues from its checkpoint, not from the end.

5a. A developer resets a processor, so that its read model is rebuilt from the log.
   5a.1. GIVEN a stopped processor that handled ten messages WHEN the developer resets it to the beginning and the app starts THEN the processor handles all ten again.
   5a.2. GIVEN a processor that handled ten messages WHEN the developer resets it to the position of the fifth message THEN the processor handles the messages after the fifth again.
   5a.3. GIVEN a running processor WHEN the developer resets it THEN its next checkpoint store fails the compare-and-set, AND it reloads the checkpoint and handles the messages from the reset position.
   5a.4. GIVEN a processor with a dead-lettered message WHEN the developer resets it to the beginning THEN the dead letter stays in the dead-letter table, AND the processor tries the message again.

5. A processor stores its checkpoint in the handler's transaction, so that a read model never applies a message twice or misses one.
   5.1. GIVEN a processor whose handler writes a read model row through the connection and transaction it gets WHEN the handler succeeds THEN the read model row and the new checkpoint are both stored.
   5.2. GIVEN the same processor WHEN the handler writes its row and then the checkpoint store fails THEN the read model row is not stored, AND the processor handles the message again.
   5.3. GIVEN a handler that uses an EF Core `DbContext` WHEN it handles a message THEN the context uses the processor's connection and transaction, AND its saved changes commit with the checkpoint.
   5.4. GIVEN a handler that uses a Marten session WHEN it handles a message THEN the session uses the processor's connection and transaction, AND its saved documents commit with the checkpoint.
   5.5. GIVEN the stored checkpoint of a processor differs from the one it expects (another instance moved it) WHEN it tries to store its next checkpoint THEN the transaction rolls back, AND the processor reads its checkpoint again before it continues.

6. A forwarder processor publishes stored messages to the bus, so that other modules receive them.
   6.1. GIVEN Core's forwarder registered as a processor WHEN the app commits a message THEN the bus receives it once, AND the forwarder's checkpoint moves past it.
   6.2. GIVEN the forwarder WHEN the bus fails to publish THEN the checkpoint doesn't move, AND the forwarder publishes the message again on retry.
   6.3. GIVEN the forwarder published a message and the checkpoint store failed WHEN it retries THEN the bus receives the message again with the same message id.

7. Only one instance runs a processor, so that two instances don't handle the same messages.
   7.1. GIVEN two app instances with the same processor on one schema WHEN both start THEN exactly one owns the processor's row, AND only that instance handles messages.
   7.2. GIVEN the owning instance stops gracefully WHEN the other instance polls next THEN it takes ownership and continues from the stored checkpoint.
   7.3. GIVEN the owning instance stops without releasing (its connection dies) WHEN the row's last update is older than the lock timeout THEN the other instance takes ownership and continues from the stored checkpoint.
   7.4. GIVEN the owning instance stops without releasing WHEN the lock timeout has not passed THEN the other instance does not handle messages.

8. A failing processor follows the e-commerce failure rules, so that the samples behave alike.
   8.1. GIVEN a handler that fails once with a transient error WHEN it handles a message THEN the processor retries after its back-off, AND then handles the message and moves on.
   8.2. GIVEN a handler that fails 3 times on a message that can't be read, or with a non-transient `PostgresException` WHEN it handles that message THEN the processor stores it in the dead-letter table with the processor name and the reason, logs "Processor '<name>' dead-lettered the message at <position> after 3 attempts; it goes on with the next one", counts `messaging.dead_lettered`, AND handles the next message.
   8.3. GIVEN a handler that keeps failing with any other error WHEN it fails the third time THEN the processor logs "Processor '<name>' is failed after 3 attempts; it keeps retrying the message", the `eventdriven.subscription.failed` gauge shows 1 for it, AND it keeps retrying with back-off.
   8.4. GIVEN a failed processor WHEN the handler succeeds THEN the gauge goes back to 0.
   8.5. GIVEN two processors on one consumer where one is failed WHEN the app commits messages THEN the other processor handles them.
   8.6. GIVEN a processor handled a message WHEN it records the handling THEN `eventdriven.subscription.lag` records the time from storing the message to handling it, under the processor's name.

### Publish-and-delete

9. The app's messages are published right after its commit, so that receivers get them without waiting for a sweep.
   9.1. GIVEN the app stores two messages and commits WHEN it asks for them to be published after the commit THEN the bus receives both, AND their rows are deleted.
   9.2. GIVEN the app stores messages and rolls back THEN nothing is published, AND no rows remain.
   9.3. GIVEN the bus fails to publish every time with a transient error WHEN the app's after-commit publish runs THEN it retries up to the retry policy's limit, the app's call doesn't throw, the failure is logged, AND the rows stay in the table for the sweep.
   9.4. GIVEN the bus accepted the first of two messages and failed on the second WHEN the after-commit publish ends THEN only the first message's row is deleted.

10. A sweep publishes leftover rows, so that a crash between commit and publish doesn't lose messages.
    10.1. GIVEN rows committed earlier than the grace period and never published WHEN the sweep runs THEN the bus receives them, AND their rows are deleted.
    10.2. GIVEN rows committed less than the grace period ago WHEN the sweep runs THEN it leaves them, so the after-commit publish can still send them.
    10.3. GIVEN the default sweep locking (row locks) and two sweeps started at the same time WHEN both pick leftover rows THEN each row is published by only one of them.
    10.3a. GIVEN sweep locking set to one sweep at a time and two sweeps started at the same time WHEN both run THEN only one of them publishes the leftover rows, AND the other returns 0 without publishing.
    10.3b. GIVEN sweep locking set to none WHEN the sweep runs THEN it publishes and deletes leftover rows without taking any lock.
    10.4. GIVEN the default retry policy and a row the bus accepts on the second attempt WHEN the sweep runs THEN the row is published and deleted in that run.
    10.5. GIVEN the default retry policy and a row the bus refuses every time WHEN the sweep runs THEN it tries the row 3 times in that run, logs the failure, leaves the row, AND publishes the other rows.
    10.6. GIVEN a retry policy with a rule "after 3 attempts with `UnreadableMessageException`, dead-letter" and a row that fails with it every time WHEN the sweep runs THEN the row is moved to the dead-letter table with the reason after the third attempt, `messaging.dead_lettered` is counted, AND the other rows are published.
    10.6a. GIVEN a retry policy with a rule that dead-letters a given exception at once WHEN the bus fails with that exception THEN the row is moved to the dead-letter table on the first attempt.
    10.6b. GIVEN a retry policy with a dead-letter rule for one exception WHEN the bus fails with another exception THEN the default applies: 3 attempts, then the row stays.
    10.7a. GIVEN a retry policy with a dead-letter rule WHEN the after-commit publish fails with the matching exception THEN that message is moved to the dead-letter table, AND it is not left for the sweep.
    10.7. GIVEN a serverless-style app with no hosted service WHEN its timer function calls the sweep method THEN leftover rows are published and deleted, AND the method returns how many it published.
    10.8. GIVEN the hosted sweep service registered WHEN rows are left behind THEN it publishes them within one sweep interval after the grace period.
    10.9. GIVEN default options WHEN a developer reads them THEN the grace period is 1 minute, the sweep interval 5 seconds and sweep locking is row locks, AND all three can be set to other values in the options.

### EF Core adapter

11. The app stores messages with its EF Core entities through `DbContextOutbox<TDbContext>`, so that they commit together.
    11.1. GIVEN a `DbContextOutbox<TDbContext>` WHEN the app adds an entity to `outbox.DbContext`, calls `outbox.Publish` with a message for it and calls `outbox.SaveChangesAndPublish()` THEN the entity and the message row commit in one transaction.
    11.2. GIVEN the same outbox WHEN saving the entity fails THEN no message row is stored, AND nothing is published.
    11.3. GIVEN the app began its own transaction on `outbox.DbContext` WHEN it calls `SaveChangesAndPublish()` THEN the message rows are written in that transaction, AND with publish-and-delete they are published only after the app commits it.
    11.4. GIVEN publish-and-delete WHEN `SaveChangesAndPublish()` commits THEN the bus receives the messages and their rows are deleted.
    11.5. GIVEN the offset-based style WHEN `SaveChangesAndPublish()` commits THEN a registered processor handles the messages.
    11.6. GIVEN the app calls `outbox.Publish` but only plain `DbContext.SaveChanges()` WHEN the context saves THEN no message row is stored, as with Wolverine, AND the README says to call `SaveChangesAndPublish()`.

### Marten adapter

12. The app stores messages with its Marten documents through `MartenOutbox`, so that they commit together.
    12.1. GIVEN a `MartenOutbox` WHEN the app stores a document in `outbox.Session`, calls `outbox.Publish` with a message for it and calls `outbox.SaveChangesAndPublish()` THEN the document and the message row commit in one transaction.
    12.2. GIVEN the same outbox WHEN saving fails THEN no message row is stored, AND nothing is published.
    12.3. GIVEN the app published only messages and stored no documents WHEN it calls `SaveChangesAndPublish()` THEN the message rows are stored.
    12.4. GIVEN publish-and-delete WHEN `SaveChangesAndPublish()` commits THEN the bus receives the messages and their rows are deleted.
    12.5. GIVEN the offset-based style WHEN `SaveChangesAndPublish()` commits THEN a registered processor handles the messages.

### Documentation

13. A developer reads the README, so that they understand both styles and when to pick which.
    13.1. GIVEN `Core.PostgreSQL/README.md` WHEN a developer reads it THEN it explains the consumer/processor split, the commit-order query and why it uses the transaction id, checkpointing in the handler's transaction, processor ownership, the publish-and-delete flow, the sweep and its retry policy, and the trade-offs between the two styles.
    13.2. GIVEN the README WHEN a developer reads the comparison THEN it says how Wolverine, MassTransit and NServiceBus store, send, delete and recover outbox messages on PostgreSQL, and which style each is closer to.
    13.3. GIVEN the README WHEN a developer looks for background THEN it links "Checkpointing the message processing", "Consumers, projectors, reactors and all that messaging jazz in Emmett", "Rebuilding event-driven read models", "Outbox, Inbox patterns and delivery guarantees explained" and "Ordering in the Postgres outbox" on event-driven.io.
    13.4. GIVEN the README's code examples WHEN a developer compares them with the tests THEN they are copied from the tests and match them.

## Implementation Decisions

- **Projects.** New `Core.PostgreSQL` (references Npgsql and `Core`) and `Core.PostgreSQL.Tests`. `Core.EntityFramework` and `Core.Marten` reference `Core.PostgreSQL` for their adapters. New `Core.Marten.Tests` for the Marten adapter scenarios; EF Core scenarios go into `Core.EntityFramework.Tests`. All new projects join `EventSourcing.NetCore.slnx`, so CI runs their tests. (Q4, Q5, Q17)
- **Schema.** Created in code when the app starts, with `create ... if not exists`, in a configurable schema, as the JVM store does. Messages table columns: `stream_id text`, `global_position bigint` from a sequence, `transaction_id xid8` (`pg_current_xact_id()`), `message_id uuid`, `message_type text`, `message_data jsonb`, `message_metadata jsonb`, `created timestamptz`; index on `(transaction_id, global_position)`. Same columns for both styles. No `streams` table, no stream position. (Q2, Q12, Q13, Q15)
- **Processors table** (offset-based only), following Emmett's `emt_processors`: processor id, status (`running`/`stopped`), instance id, last processed transaction id and global position, created and last updated times. Checkpoint and ownership are one row. (Q7, Q8, Q13)
- **Dead-letter table**, used by both styles: the message's columns plus the processor name (offset-based) or `publish` (publish-and-delete), the reason and the time. Follows the JVM's `subscription_dead_letters`. (Q10, Q11)
- **Stream id.** Each stored message takes an entity id; without one, a random UUID string. (Q12)
- **Message id.** A random UUID per message when the app publishes it, as the JVM store does; the bus receives the message with that id, so a receiver can deduplicate.
- **Metadata.** Correlation id, causation id, customer id and trace context come from Core's `MessageContext` when storing, and are restored when a processor handles the message or the bus publishes it, as the e-commerce subscriptions do. Messages are serialized with Core's `MessageSerializer` and named with its `MessageTypeMapper`.
- **Bus.** Both styles publish through Core's `IMessageBus`, so they work with the in-memory, Kafka and RabbitMQ buses.
- **Consumer.** One per registered outbox. Polls every poll interval (default 100 ms, as the JVM store) in batches of 100 with the commit-order query from "Checkpointing the message processing", from the earliest checkpoint of its processors. No LISTEN/NOTIFY. Forwards each batch to all its processors. (Q6, Q9 posts)
- **Start position and reset.** A processor without a stored checkpoint starts at the beginning (default) or at the end of the log: the last committed message's transaction id and global position when it first claims its row. A reset method sets a processor's stored checkpoint to the beginning or to a given position; a running owner then fails its next compare-and-set and reloads. Dead letters are not removed by a reset. (Q18)
- **Processor.** Named, with the message types it handles and its handler. Runs the handler for each message it hasn't handled and stores the checkpoint with a compare-and-set on the previous checkpoint, in one transaction it opens; the handler receives that connection and transaction. A failed compare-and-set rolls back and reloads the checkpoint. Core provides a forwarder processor that publishes to `IMessageBus`, and a processor that hands messages to the handlers registered through Core's `MessageProcessor`, as `MartenEventPublisher` does. (Q6, Q8)
- **Ownership.** Before polling, a processor claims its row as Emmett's `emt_try_acquire_processor_lock` does: under `pg_try_advisory_xact_lock` on a hash of the processor id, it upserts the row as `running` for its instance id when the row is unowned, `stopped`, already its own, or not updated for longer than the lock timeout (default 300 seconds, Emmett's default). Each checkpoint store refreshes the last update time. Graceful stop sets the row to `stopped`. (Q7)
- **Failures** of the offset-based processors follow `MartenEventPublisher`: exponential back-off with jitter starting at the retry interval (default 1 second), after 3 attempts dead-letter an unreadable message or a non-transient `PostgresException`, otherwise mark failed with `EventStoreObservations.SubscriptionFailed` and keep retrying, `SubscriptionRecovered` when it succeeds; `DeadLetterCount` and `EventStoreObservations.Delivered` as there. The existing metric names stay; the processor name is their subscription label. (Q10)
- **Retry policy** (publish-and-delete). Passed in through the options as rules per exception type, as Wolverine's sending failure policies: each rule says how many attempts and then dead-letter. Without a matching rule: 3 attempts in the run, then leave the row. The default policy has no rules, so it never dead-letters. Attempts are counted in memory within one after-commit publish or one sweep run, as Wolverine's `Envelope.SendAttempts`; no column stores them, so both styles' messages tables stay identical. (Q11, Q20, Q22)
- **Publish-and-delete after commit.** Plain Npgsql: the app stores messages on its connection and transaction and, after commit, calls publish for the messages it stored. Each message the bus accepts has its row deleted by message id; a message a dead-letter rule matches is moved to the dead-letter table; otherwise, after its attempts, the row stays for the sweep. The call does not throw for publish failures; it logs them. (Q3, Q11, Q22)
- **Sweep.** One method: select rows older than the grace period, limited to a batch, with the configured sweep locking: `RowLocks` (default) selects in a transaction with `for update skip locked`; `SingleSweep` runs the sweep in a transaction under `pg_try_advisory_xact_lock` on a hash of the schema name and returns 0 when another sweep holds it; `None` takes no lock. Then publish each with the retry policy, delete the published ones, dead-letter the ones a rule says to; returns the number published. Defaults follow Wolverine's durability agent, which Marten uses: grace period 1 minute (`StaleNodeTimeout`), sweep interval 5 seconds (`NodeReassignmentPollingTime`). Optional hosted service that calls the sweep every sweep interval. (Q3, Q19)
- **Outbox API.** One scoped outbox per style with the same shape, following Wolverine's `IDbContextOutbox<TDbContext>`: `Publish(message, streamId?)` collects messages in memory; saving writes them in the caller's transaction; with publish-and-delete, publishing happens after that commit. (Q21, Q23)
  - Plain Npgsql: `Store(connection, transaction)` inserts the collected messages; after the app commits, `PublishStored()` publishes them (publish-and-delete; does nothing for offset-based).
  - EF Core (`Core.EntityFramework`): `DbContextOutbox<TDbContext>` exposes `DbContext`; `SaveChangesAndPublish()` begins a transaction on the context unless the app has one, calls `SaveChanges`, inserts the message rows with SQL on the context's connection and transaction, commits if it began the transaction, then publishes. No EF mapping, no interceptor: Core.PostgreSQL owns the table. Plain `SaveChanges` stores no messages.
  - Marten (`Core.Marten`): `MartenOutbox` exposes `Session`; `Publish` queues the insert with `QueueSqlCommand`, so it runs in the same batch and transaction and counts as work when no documents changed; `SaveChangesAndPublish()` calls `SaveChangesAsync` and then publishes.
- **Work added to existing operations.** None for code that doesn't use the outbox: plain `SaveChanges`/`SaveChangesAsync` are unchanged. `SaveChangesAndPublish()` adds one insert of the message rows to the transaction (Q4, Q23) and, with publish-and-delete, one publish per message and one delete after the commit (Q3).
- **DI registration.** One extension per style registers its options (schema, poll interval, batch size, lock timeout, retry interval, grace period, sweep interval, sweep locking, retry policy), the scoped outbox, the consumer as a hosted service (offset-based) and the optional sweep hosted service (publish-and-delete). `Core.EntityFramework` and `Core.Marten` add extensions that register `DbContextOutbox<TDbContext>` and `MartenOutbox`.
- **README.** `Core.PostgreSQL/README.md`, following `readme-writer`, with code examples copied from the tests and links to the five event-driven.io articles. (Q9, note during specification)

## Testing Decisions

- Tests describe what an app does and observes: Given (stored state), When (the app stores, commits, the consumer polls, the sweep runs, an instance stops), Then (what reached the bus, what processors handled, what rows remain, logs and metrics). They are written to read as samples. No test reaches into internal classes. (Q9, Q17)
- Each test class builds a .NET host with the outbox registered through its DI extension, on a real PostgreSQL from `PostgresContainerFixture`, in its own schema, with Core's `InMemoryMessageBus` and a recording handler. No Kafka or RabbitMQ. Scenarios use their own ids so they don't depend on each other. (Q17)
- `Core.PostgreSQL.Tests` covers groups 1 to 10 and 5a with plain Npgsql. `Core.EntityFramework.Tests` covers group 11 and 5.3; `Core.Marten.Tests` covers group 12 and 5.4.
- Time-based behaviour (grace period, lock timeout, back-off) uses short configured values in tests. The crash in 7.3 and 10.1 is simulated by committing rows without calling `PublishStored()`, or by claiming ownership and dropping the connection without the graceful stop. A bus that refuses messages is the in-memory bus with a handler or route that fails, not a fake bus.
- Logs that a scenario expects (8.2, 8.3, 9.3) are captured and asserted; no other errors may appear.
- Prior art: the JVM `PostgreSQLEventStoreTests` (commit-order, rollback and gap scenarios), Emmett's `postgreSQLProcessorLock.int.spec.ts` (ownership and takeover), `Core.EntityFramework.Tests` (EF Core on `PostgresContainerFixture`), and the e-commerce `DurablePurchaseTests` (redelivery after a failed transaction).
- Tests run through the Ogooreck MCP server's `ogooreck_test_run`, and the full CI-equivalent runs before the work is reported done.

## Out of Scope

- A full event store: streams, expected versions, reading a stream. (Q2)
- Deleting rows from the offset-based log, partitioning or archiving it. The README mentions that the log grows. (Q12)
- Both styles in one table or schema. (Q15)
- LISTEN/NOTIFY or logical replication to wake the consumer.
- Kafka and RabbitMQ in these tests. (Q17)
- Changing any sample to use Core.PostgreSQL.
- A SaveChanges interceptor or Marten session listener; the outbox wrappers replace them. (Q23)
- Storing attempt counts. (Q22)
- A circuit breaker for the bus; the default policy leaves rows for the next sweep instead. (Q24)

## Further Notes

- 13.1's README also covers starting at the end and resetting a processor, and links the rebuild article for blue/green rebuilds, which this spec doesn't build.
- Research: `outbox-libraries/findings.md` (Wolverine, MassTransit, NServiceBus), `jvm-postgresql-event-store/findings.md`, `emmett-processor-locks/findings.md`, `blog-posts/findings.md`.

