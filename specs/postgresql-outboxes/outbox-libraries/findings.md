# How Wolverine, MassTransit and NServiceBus run a PostgreSQL outbox

Sources: Context7 docs and source excerpts (/jasperfx/wolverine, /masstransit/masstransit, /websites/particular_net), read on 2026-12-09.

## Wolverine (with Marten)

- Handler code calls `IMartenOutbox.SendAsync` (or returns cascading messages). Nothing is sent yet.
- `SaveChangesAsync` writes the documents/events and one row per outgoing message to `wolverine_outgoing_envelopes` in the same transaction and the same batched command.
- After commit, the same process hands the in-memory envelopes to its sending agents. When the broker acknowledges, the row is deleted ("Outgoing messages are deleted in the durable outbox upon successful sending acknowledgements").
- Each row has `owner_id`, the number of the node that sends it. If that node dies, another node releases its rows (`owner_id = 0`), and the durability agent loads unowned rows per destination (`where owner_id = 0 and destination = @destination`, batch of `RecoveryBatchSize`) and sends them. Setting `owner_id = 0` by hand "bumps" a stuck row.
- No global order: recovered rows are sent in whatever order the batch returns, and a recovered message can arrive after newer ones that were sent directly.
- `DurabilityMode.Serverless` turns off the background agents and makes every sending endpoint inline: the message is sent during the request, no recovery process runs. `DurabilityMode.Solo` assumes one node and recovers faster on restart.

## MassTransit (Entity Framework Core bus outbox)

- Tables: `OutboxState` (one row per DbContext save that published: `OutboxId`, `LockId`, `Created`, `Delivered`, `LastSequenceNumber`, row version) and `OutboxMessage` (`SequenceNumber` identity, `OutboxId`, `MessageId`, `MessageType`, `Body`, `Headers`, `DestinationAddress`, ...). `InboxState` for consumer deduplication.
- Publish/Send in a scope write to `DbSet<OutboxMessage>`; they become durable when the app calls `SaveChangesAsync`. After commit, the scope notifies the delivery service (`IBusOutboxNotification`) so it does not wait for the next poll.
- `BusOutboxDeliveryService` is a hosted service. In a transaction it locks one `OutboxState` row with the provider's lock statement (on PostgreSQL `... for update skip locked`), sends its messages ordered by `SequenceNumber` (`MessageDeliveryLimit`, default 100), records `LastSequenceNumber`, and deletes the state and messages once all are delivered. With no work it waits `QueryDelay` or a notification.
- Ordering only inside one outbox (one save). Different outboxes are delivered in parallel by different instances, so no global order.
- `DisableDeliveryService()` leaves rows in the table: another process must deliver them.

## NServiceBus (SQL persistence on PostgreSQL)

- Table `<Endpoint>OutboxData`: `MessageId` (incoming message id, primary key), `Dispatched`, `DispatchedAt`, `PersistenceVersion`, `Operations` (jsonb with all outgoing messages of that handling).
- Handling an incoming message: check the outbox row for its id. If it exists and is dispatched, skip (deduplication). Otherwise run handlers, store business data and the outbox row in one transaction, commit, dispatch the operations, then `update ... set "Dispatched" = true, "DispatchedAt" = @DispatchedAt, "Operations" = '[]'`.
- No poller: if the process dies after commit, the broker redelivers the incoming message, the row is found not dispatched, and the operations are dispatched then.
- Cleanup deletes dispatched rows older than a retention period in batches (`delete ... where ctid in (select ctid ... where "Dispatched" = true and "DispatchedAt" < @DispatchedBefore limit @BatchSize)`).
- Outside a handler (HTTP request), the transactional session stores the outbox row and sends a control message to the endpoint's own queue; when it arrives, the endpoint dispatches the pending operations (or delays the control message if the transaction has not committed yet).
- Ordering: none across handlings; messages of one handling are dispatched together.

## What this means for the two styles

- Offset-based (JVM style): rows are never deleted by the publisher; a reader keeps a checkpoint and reads in commit order (`transaction_id`, `global_position`). Gives a global order and replay, needs a long-running poller.
- Publish-and-delete (Wolverine/Marten style): the writer sends right after commit and deletes on success; only leftovers need a sweeper, which can run anywhere and in any order. No checkpoint, no order guarantee, fits serverless because nothing has to run between requests except an occasional sweep.

## Follow-up: Wolverine defaults, send attempts and EF Core (2026-12-09)

- `DurabilitySettings`: `NodeReassignmentPollingTime` 5 s, `StaleNodeTimeout` 1 min, `ScheduledJobPollingTime` 5 s, `HealthCheckPollingTime` 10 s.
- Send attempts are counted in memory on the envelope (`Envelope.SendAttempts`), incremented each time a sending failure policy is evaluated. Policies: `opts.SendingFailure.OnException<TimeoutException>().RetryTimes(3).Then.MoveToErrorQueue()`, `.Discard()`, `.ScheduleRetry(...)`. Without a matching policy, the sending agent retries and trips a circuit breaker. `DeliverBy` discards expired messages.
- EF Core: the app uses `IDbContextOutbox<TDbContext>`: `outbox.DbContext.Items.Add(item)`, `await outbox.PublishAsync(message)`, `await outbox.SaveChangesAndFlushMessagesAsync()` (commit, then flush to the sending agents). `IDbContextOutbox` needs `Enroll(dbContext)` first. If the model has `modelBuilder.MapWolverineEnvelopeStorage()`, outgoing messages are EF Core entities; otherwise Wolverine writes them with raw SQL in the DbContext's transaction. No SaveChanges interceptor.
