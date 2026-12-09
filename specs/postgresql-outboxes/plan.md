# Plan: Core.PostgreSQL: two outbox styles on one table structure

Revision: 4. Built from spec r5. r2 applies `reviews/20261209T183000_plan_r1_review.md`.

Spec: `spec.md`. Q&A: `qa.md`.

## Terms

- **Offset-based outbox**: messages stay in the messages table; a consumer reads them in commit order and hands them to processors, each with its own checkpoint (Emmett, JVM store).
- **Publish-and-delete outbox**: messages are published right after the commit and their rows deleted once the bus accepts them; a sweep publishes leftovers (Wolverine with Marten).
- **Messages table**: `stream_id`, `global_position`, `transaction_id`, `message_id`, `message_type`, `message_data`, `message_metadata`, `created`; the same columns in both styles; one style per schema.
- **Consumer**: polls the messages table in commit order and forwards batches to its processors.
- **Processor**: named handler with the message types it handles; owns its checkpoint and ownership row in the processors table.
- **Forwarder**: Core's processor that publishes every message it handles to `IMessageBus`.
- **Sweep**: the method that publishes leftover publish-and-delete rows older than the grace period.
- **Retry policy**: rules per exception type for publish-and-delete; without a matching rule, 3 attempts in the run, then the row stays.
- **Outbox (API)**: the scoped service per style: `Publish(message, streamId?)`, `Store(connection, transaction)`, `PublishStored()`; `DbContextOutbox<TDbContext>` and `MartenOutbox` with `SaveChangesAndPublish()`.
- **The bus**: Core's `InMemoryMessageBus` with a handler that records what it receives.

## Order and why

1. Publish-and-delete first: the smaller style, and it brings the project, the schema code, the outbox API, metadata and serialization that step 2 reuses.
2. Offset-based next: consumer, processors, ownership, failures, start and reset. Group 5 needs a handler that uses EF Core and one that uses Marten, so this step also adds those two tests (5.3, 5.4) and creates `Core.Marten.Tests`.
3. The EF Core and Marten outbox wrappers, one shape for both.
4. The README, whose examples are copied from the tests of steps 1 to 3.

No existing test breaks: every step adds projects or new code; step 3 adds project references to `Core.EntityFramework` and `Core.Marten` without changing their behaviour.

---

## Step 1. Publish-and-delete outbox with plain Npgsql

```text
Use the `implement-step` skill.

What to build
An app stores its own row and messages in one Npgsql transaction through the scoped outbox (`Publish(message, streamId?)`, then `Store(connection, transaction)`), commits, and calls `PublishStored()`: the messages go to `IMessageBus` and their rows are deleted. Rows left behind are published by the sweep method and by the optional hosted sweep service, with the retry policy (rules per exception; default 3 attempts in the run, then leave the row). The schema (messages table and dead-letter table) is created on start in the configured schema.

Context
- New project `Core.PostgreSQL` (references Npgsql and `Core`) and `Core.PostgreSQL.Tests`; add both to `EventSourcing.NetCore.slnx`. Package versions come from `Directory.Packages.props` (Npgsql is already there).
- Bus: `Core/Messaging/IMessageBus.cs`, `Core/Messaging/InMemoryMessageBus.cs`.
- Metadata: `Core/Messaging/MessageContext.cs` (`Inherit`, `Publishing`), `Core/Messaging/MessageValues.cs`.
- Serialization: `Core/Messaging/MessageSerializer.cs`, `MessageTypeMapper.cs`.
- Dead-letter count: `Core/Messaging/DeadLetterCount.cs`.
- Spec decisions to follow exactly: Schema, Dead-letter table, Stream id, Message id, Metadata, Bus, Retry policy, Publish-and-delete after commit, Sweep, Outbox API (plain Npgsql part), DI registration (publish-and-delete part).

Similar code
- JVM `EventSourcing.JVM/samples/e-commerce/src/main/java/io/eventdriven/core/eventstore/postgresql/PostgreSQLEventStore.java`: schema created in code, `pg_current_xact_id()`, message rows (copy the column types).
- Sweep grace period: Wolverine's `StaleNodeTimeout` notes in `outbox-libraries/findings.md`. Row locks: MassTransit notes there. Advisory lock: Emmett notes in `emmett-processor-locks/findings.md`.
- Retry rules shape: Wolverine's `SendingFailure.OnException<T>().RetryTimes(3).Then.MoveToErrorQueue()` in `outbox-libraries/findings.md`.
- Fixture: `Core.Testing/Fixtures/PostgresContainerFixture.cs`; host-based tests like `Core.EntityFramework.Tests`.

Blocked by
None

Acceptance criteria
- 2.1. GIVEN an open connection and transaction WHEN the app inserts its own row, stores two messages for entity `order-1` and commits THEN both messages are in the messages table with stream id `order-1`, consecutive global positions, the same transaction id and their type names.
- 2.2. GIVEN an open connection and transaction WHEN the app inserts its own row, stores a message and rolls back THEN neither its row nor the message is stored, AND nothing reaches the bus.
- 2.3. GIVEN a message stored without an entity id WHEN the transaction commits THEN its row has a random stream id, different from that of any other message stored without one.
- 2.4. GIVEN a message context with a correlation id, causation id, customer id and an active trace WHEN the app stores a message THEN the row's metadata holds those values, AND the bus receives the message with the same correlation id and the trace continues from the one that stored it.
- 2.5. GIVEN a message type mapped to a type name WHEN the app stores it THEN the row's message type is that name and its data is the message serialized with Core's `MessageSerializer`.
- 9.1. GIVEN the app stores two messages and commits WHEN it asks for them to be published after the commit THEN the bus receives both, AND their rows are deleted.
- 9.2. GIVEN the app stores messages and rolls back THEN nothing is published, AND no rows remain.
- 9.3. GIVEN the bus fails to publish every time with a transient error WHEN the app's after-commit publish runs THEN it retries up to the retry policy's limit, the app's call doesn't throw, the failure is logged, AND the rows stay in the table for the sweep.
- 9.4. GIVEN the bus accepted the first of two messages and failed on the second WHEN the after-commit publish ends THEN only the first message's row is deleted.
- 10.1. GIVEN rows committed earlier than the grace period and never published WHEN the sweep runs THEN the bus receives them, AND their rows are deleted.
- 10.2. GIVEN rows committed less than the grace period ago WHEN the sweep runs THEN it leaves them, so the after-commit publish can still send them.
- 10.3. GIVEN the default sweep locking (row locks) and two sweeps started at the same time WHEN both pick leftover rows THEN each row is published by only one of them.
- 10.3a. GIVEN sweep locking set to one sweep at a time and two sweeps started at the same time WHEN both run THEN only one of them publishes the leftover rows, AND the other returns 0 without publishing.
- 10.3b. GIVEN sweep locking set to none WHEN the sweep runs THEN it publishes and deletes leftover rows without taking any lock.
- 10.4. GIVEN the default retry policy and a row the bus accepts on the second attempt WHEN the sweep runs THEN the row is published and deleted in that run.
- 10.5. GIVEN the default retry policy and a row the bus refuses every time WHEN the sweep runs THEN it tries the row 3 times in that run, logs the failure, leaves the row, AND publishes the other rows.
- 10.6. GIVEN a retry policy with a rule "after 3 attempts with `UnreadableMessageException`, dead-letter" and a row that fails with it every time WHEN the sweep runs THEN the row is moved to the dead-letter table with the reason after the third attempt, `messaging.dead_lettered` is counted, AND the other rows are published.
- 10.6a. GIVEN a retry policy with a rule that dead-letters a given exception at once WHEN the bus fails with that exception THEN the row is moved to the dead-letter table on the first attempt.
- 10.6b. GIVEN a retry policy with a dead-letter rule for one exception WHEN the bus fails with another exception THEN the default applies: 3 attempts, then the row stays.
- 10.7a. GIVEN a retry policy with a dead-letter rule WHEN the after-commit publish fails with the matching exception THEN that message is moved to the dead-letter table, AND it is not left for the sweep.
- 10.7. GIVEN a serverless-style app with no hosted service WHEN its timer function calls the sweep method THEN leftover rows are published and deleted, AND the method returns how many it published.
- 10.8. GIVEN the hosted sweep service registered WHEN rows are left behind THEN it publishes them within one sweep interval after the grace period.
- 10.9. GIVEN default options WHEN a developer reads them THEN the grace period is 1 minute, the sweep interval 5 seconds and sweep locking is row locks, AND all three can be set to other values in the options.

Tests
- 2.1: StoringTwoMessagesWithDataCommitsThemWithTheEntityAsStreamId - asserts both rows, stream id `order-1`, consecutive global positions, one transaction id, type names
- 2.2: RollingBackStoresNeitherDataNorMessages - asserts no app row, no message row, bus received nothing
- 2.3: MessageWithoutEntityIdGetsARandomStreamId - asserts two such messages have different non-empty stream ids
- 2.4: StoredMessageCarriesTheMessageContextToTheBus - asserts metadata columns hold correlation, causation, customer, trace; the bus gets the same correlation id and the trace continues
- 2.5: StoredMessageUsesTheMappedTypeNameAndSerializer - asserts `message_type` is the mapped name, `message_data` equals `MessageSerializer.Write`
- 9.1: PublishingAfterCommitSendsMessagesAndDeletesRows - asserts the bus got both, no rows left
- 9.2: RolledBackMessagesAreNeverPublished - asserts bus empty, no rows
- 9.3: FailedAfterCommitPublishKeepsRowsForTheSweep - asserts 3 attempts, no exception, an error log, rows kept
- 9.4: OnlyAcceptedMessagesAreDeleted - asserts first row gone, second row kept
- 10.1: SweepPublishesRowsOlderThanTheGracePeriod - asserts bus got them, rows gone
- 10.2: SweepLeavesRowsYoungerThanTheGracePeriod - asserts rows kept, bus empty
- 10.3: RowLockedSweepsShareRowsWithoutDuplicatesByDefault - starts two sweeps together; asserts each message id received once
- 10.3a: OnlyOneSingleSweepRunsAtATime - starts two sweeps together; asserts each message id received once, one sweep returned 0
- 10.3b: UnlockedSweepPublishesLeftoverRows - asserts bus got them, rows gone
- 10.4: SweepPublishesARowAcceptedOnTheSecondAttempt - asserts published and deleted in one run
- 10.5: SweepLeavesARowTheBusKeepsRefusing - asserts 3 attempts, error log, row kept, other rows published
- 10.6: DeadLetterRuleMovesTheRowAfterItsAttempts - asserts dead-letter row with reason after 3rd attempt, `messaging.dead_lettered` counted, other rows published
- 10.6a: DeadLetterRuleWithoutRetriesMovesTheRowAtOnce - asserts dead-lettered on the first attempt
- 10.6b: OtherErrorsFallBackToTheDefault - asserts 3 attempts, row kept
- 10.7a: AfterCommitPublishDeadLettersOnAMatchingRule - asserts dead-letter row, no row left for the sweep
- 10.7: SweepMethodWorksWithoutAHostedService - asserts returns the count published, rows gone
- 10.8: HostedSweepPublishesLeftoverRows - asserts rows published within one sweep interval after the grace period
- 10.9: DefaultsAreOneMinuteGraceFiveSecondSweepAndRowLocks - asserts the option defaults; the other tests set short values through the same options
- extra: StoringNoMessagesWritesNothing - covers `Store` with nothing published
- extra: SchemaNameIsRespected - covers a non-default schema; tables appear only there
- extra: SweepOnEmptyTableReturnsZero - covers the empty branch
- extra: DeadLetterRowKeepsTheOriginalColumns - covers the dead-letter shape (message columns, `publish`, reason, time)

Rules for this step: write each failing test first, run tests through the Ogooreck MCP server's `ogooreck_test_run`, run `dotnet format` on the changed projects, and end with the CI-equivalent run from AGENTS.md (root solution in Release with the CI filter, then Marten.Integration.Tests). Build only what this step names and its criteria need. Do not add abstractions, options or features the spec does not list; if something can't be built as the spec says, stop and report it instead of inventing a solution. Use the names from the spec (consumer, processor, outbox, sweep, retry policy).
A failing bus is the in-memory bus with a handler or route that fails, not a fake bus. Crashes are simulated by committing without calling `PublishStored()`. Logs a test expects are captured and asserted.
```

---

## Step 2. Offset-based outbox: consumer and processors

```text
Use the `implement-step` skill.

What to build
The offset-based style on the same messages table and outbox API: a consumer, registered as a hosted service, polls in commit order and forwards batches to processors. Each processor stores its checkpoint in the handler's transaction (the handler gets the connection and transaction), owns its row in the processors table as Emmett does, follows the e-commerce failure rules, can start at the beginning or the end, and can be reset. Core provides a forwarder processor (to `IMessageBus`) and a processor that hands messages to the handlers registered through `MessageProcessor`.

Context
- Builds on step 1's `Core.PostgreSQL` (schema code, outbox API, metadata, serializer). `PublishStored()` does nothing for this style.
- Failure rules to copy: `Core.Marten/Subscriptions/MartenEventPublisher.cs` (retry pipeline, `FailsForGood`, log texts, `EventStoreObservations.SubscriptionFailed/Recovered/Delivered`, `DeadLetterCount`). Retry interval default as `Core.Marten/MartenConfig.cs` `SubscriptionRetryInterval` (1 s). Log texts say "Processor" where `MartenEventPublisher` says "Subscription", as spec 8.2 and 8.3 quote.
- Handlers: `Core/Messaging/MessageProcessor.cs`.
- Observability: `Core/OpenTelemetry/EventStoreObservations.cs` (metric names stay; the processor name is the subscription label).
- New `Core.Marten.Tests` project (add to the slnx) for 5.4; 5.3 goes into `Core.EntityFramework.Tests` (fixture `Core.EntityFramework.Tests/Fixtures/EfCorePostgresContainerFixture.cs`). Both test projects reference `Core.PostgreSQL`.
- Spec decisions to follow exactly: Processors table, Consumer, Start position and reset, Processor, Ownership, Failures, DI registration (offset-based part).

Similar code
- JVM `PostgreSQLSubscription.java` (poll query, batch of 100, cursor) and `PostgreSQLEventStoreTests.java` (commit-order, rollback gap and parallel-append tests to port).
- Emmett `../emmett/src/packages/emmett-postgresql/src/eventStore/schema/processors/processorsLocks.ts` (ownership SQL), `schema/storeProcessorCheckpoint.ts` (compare-and-set), `projections/locks/postgreSQLProcessorLock.int.spec.ts` (ownership and takeover tests). Notes in `emmett-processor-locks/findings.md`.
- Poll query from `blog-posts/findings.md` ("Checkpointing the message processing").
- E-commerce `Sample/ECommerce/ECommerce.Tests/Purchase/DurablePurchaseTests.cs` (redelivery after a failed transaction).

Blocked by
Step 1

Acceptance criteria
- 1.1. GIVEN an empty schema WHEN the app registers the offset-based outbox and starts THEN the schema has the messages table, the processors table and the dead-letter table, and the global position sequence.
- 1.2. GIVEN an empty schema WHEN the app registers the publish-and-delete outbox and starts THEN the schema has the messages table and the dead-letter table, and no processors table.
- 1.3. GIVEN the tables already exist WHEN the app starts again THEN start succeeds and no stored row changes.
- 1.4. GIVEN both styles' messages tables WHEN a developer compares their columns THEN they have the same names and types.
- 3.1. GIVEN a registered processor WHEN the app commits three messages in one transaction THEN the processor handles them in global position order.
- 3.2. GIVEN two transactions where the one that took the lower global position commits last WHEN the consumer polls between the commits THEN the processor handles nothing until both commit, AND then handles the message of the transaction that started first before the other one.
- 3.3. GIVEN a transaction that took global positions and rolled back WHEN later messages are committed THEN the processor handles the later messages despite the gap.
- 3.4. GIVEN a processor that handles only `OrderPlaced` WHEN the app commits 250 messages of other types and then one `OrderPlaced` THEN the processor handles that `OrderPlaced`, AND its checkpoint is at or past it.
- 3.5. GIVEN two processors on one consumer WHEN the app commits a message THEN each processor handles it once, AND each has its own checkpoint.
- 4.1. GIVEN a processor that handled five messages WHEN the app restarts THEN the processor handles only messages committed after them.
- 4.2. GIVEN two processors where one is behind WHEN the consumer starts THEN it reads from the earlier checkpoint, AND the processor that is ahead handles none of the messages it already handled.
- 4.3. GIVEN a new processor added to an app whose log already has messages WHEN the app starts THEN the processor handles all messages from the beginning of the log.
- 4.4. GIVEN a new processor configured to start at the end WHEN the app starts on a log that already has messages THEN the processor handles none of them, AND handles messages committed after it started.
- 4.5. GIVEN a processor configured to start at the end that has a stored checkpoint WHEN the app restarts THEN it continues from its checkpoint, not from the end.
- 5.1. GIVEN a processor whose handler writes a read model row through the connection and transaction it gets WHEN the handler succeeds THEN the read model row and the new checkpoint are both stored.
- 5.2. GIVEN the same processor WHEN the handler writes its row and then the checkpoint store fails THEN the read model row is not stored, AND the processor handles the message again.
- 5.3. GIVEN a handler that uses an EF Core `DbContext` WHEN it handles a message THEN the context uses the processor's connection and transaction, AND its saved changes commit with the checkpoint.
- 5.4. GIVEN a handler that uses a Marten session WHEN it handles a message THEN the session uses the processor's connection and transaction, AND its saved documents commit with the checkpoint.
- 5.5. GIVEN the stored checkpoint of a processor differs from the one it expects (another instance moved it) WHEN it tries to store its next checkpoint THEN the transaction rolls back, AND the processor reads its checkpoint again before it continues.
- 5a.1. GIVEN a stopped processor that handled ten messages WHEN the developer resets it to the beginning and the app starts THEN the processor handles all ten again.
- 5a.2. GIVEN a processor that handled ten messages WHEN the developer resets it to the position of the fifth message THEN the processor handles the messages after the fifth again.
- 5a.3. GIVEN a running processor WHEN the developer resets it THEN its next checkpoint store fails the compare-and-set, AND it reloads the checkpoint and handles the messages from the reset position.
- 5a.4. GIVEN a processor with a dead-lettered message WHEN the developer resets it to the beginning THEN the dead letter stays in the dead-letter table, AND the processor tries the message again.
- 6.1. GIVEN Core's forwarder registered as a processor WHEN the app commits a message THEN the bus receives it once, AND the forwarder's checkpoint moves past it.
- 6.2. GIVEN the forwarder WHEN the bus fails to publish THEN the checkpoint doesn't move, AND the forwarder publishes the message again on retry.
- 6.3. GIVEN the forwarder published a message and the checkpoint store failed WHEN it retries THEN the bus receives the message again with the same message id.
- 7.1. GIVEN two app instances with the same processor on one schema WHEN both start THEN exactly one owns the processor's row, AND only that instance handles messages.
- 7.2. GIVEN the owning instance stops gracefully WHEN the other instance polls next THEN it takes ownership and continues from the stored checkpoint.
- 7.3. GIVEN the owning instance stops without releasing (its connection dies) WHEN the row's last update is older than the lock timeout THEN the other instance takes ownership and continues from the stored checkpoint.
- 7.4. GIVEN the owning instance stops without releasing WHEN the lock timeout has not passed THEN the other instance does not handle messages.
- 8.1. GIVEN a handler that fails once with a transient error WHEN it handles a message THEN the processor retries after its back-off, AND then handles the message and moves on.
- 8.2. GIVEN a handler that fails 3 times on a message that can't be read, or with a non-transient `PostgresException` WHEN it handles that message THEN the processor stores it in the dead-letter table with the processor name and the reason, logs "Processor '<name>' dead-lettered the message at <position> after 3 attempts; it goes on with the next one", counts `messaging.dead_lettered`, AND handles the next message.
- 8.3. GIVEN a handler that keeps failing with any other error WHEN it fails the third time THEN the processor logs "Processor '<name>' is failed after 3 attempts; it keeps retrying the message", the `eventdriven.subscription.failed` gauge shows 1 for it, AND it keeps retrying with back-off.
- 8.4. GIVEN a failed processor WHEN the handler succeeds THEN the gauge goes back to 0.
- 8.5. GIVEN two processors on one consumer where one is failed WHEN the app commits messages THEN the other processor handles them.
- 8.6. GIVEN a processor handled a message WHEN it records the handling THEN `eventdriven.subscription.lag` records the time from storing the message to handling it, under the processor's name.

Tests
- 1.1: OffsetBasedStartCreatesMessagesProcessorsAndDeadLetterTables - asserts the three tables and the sequence exist
- 1.2: PublishAndDeleteStartCreatesNoProcessorsTable - asserts messages and dead-letter tables, no processors table
- 1.3: StartingTwiceKeepsStoredRows - asserts start succeeds, row counts unchanged
- 1.4: BothStylesHaveTheSameMessagesColumns - asserts names and types from `information_schema` match across two schemas
- 3.1: ProcessorHandlesOneTransactionsMessagesInOrder - asserts handled order equals global position order
- 3.2: LateCommittingTransactionIsNotSkipped - asserts nothing handled between commits, then the earlier-started transaction's message first
- 3.3: RolledBackPositionsDontStopProcessing - asserts later messages handled after a gap
- 3.4: ProcessorFindsItsTypeAfterManyOthers - asserts the one `OrderPlaced` handled and checkpoint at or past it
- 3.5: TwoProcessorsEachHandleTheMessageOnce - asserts one handling each and two checkpoints
- 4.1: RestartContinuesFromTheCheckpoint - asserts only new messages handled after restart
- 4.2: ConsumerReadsFromTheEarliestCheckpoint - asserts the ahead processor handles nothing twice
- 4.3: NewProcessorStartsAtTheBeginning - asserts all existing messages handled
- 4.4: ProcessorStartingAtTheEndSkipsExistingMessages - asserts none of the old, all new handled
- 4.5: StoredCheckpointWinsOverStartAtTheEnd - asserts continues from checkpoint
- 5.1: HandlerRowAndCheckpointCommitTogether - asserts read model row and checkpoint stored
- 5.2: FailedCheckpointRollsBackTheHandlerRow - asserts no read model row, message handled again
- 5.3 (Core.EntityFramework.Tests): DbContextHandlerCommitsWithTheCheckpoint - asserts the DbContext used the processor's transaction and its row committed with the checkpoint
- 5.4 (Core.Marten.Tests): MartenHandlerCommitsWithTheCheckpoint - asserts the session used the processor's transaction and its document committed with the checkpoint
- 5.5: MovedCheckpointMakesTheProcessorReload - asserts rollback and continuation from the reloaded checkpoint
- 5a.1: ResetToTheBeginningReprocessesEverything - asserts all ten handled again
- 5a.2: ResetToAPositionReprocessesAfterIt - asserts messages after the fifth handled again
- 5a.3: ResetWhileRunningIsPickedUp - asserts compare-and-set fails, processor continues from the reset position
- 5a.4: ResetKeepsDeadLetters - asserts dead letter stays, message tried again
- 6.1: ForwarderPublishesEachMessageOnce - asserts bus got it once, checkpoint past it
- 6.2: ForwarderKeepsTheCheckpointWhenTheBusFails - asserts checkpoint unchanged, published on retry
- 6.3: ForwarderRepublishesWithTheSameMessageId - asserts the bus got the same message id twice
- 7.1: OnlyOneInstanceOwnsAProcessor - asserts one owner row and handling by that instance only
- 7.2: GracefulStopHandsOverOwnership - asserts the other instance continues from the checkpoint
- 7.3: StaleOwnerIsTakenOverAfterTheLockTimeout - asserts takeover after the timeout
- 7.4: StaleOwnerBlocksBeforeTheLockTimeout - asserts no handling before the timeout
- 8.1: TransientFailureIsRetried - asserts handled after the back-off
- 8.2: PermanentFailureIsDeadLetteredAfterThreeAttempts - asserts dead-letter row with processor and reason, the log text, `messaging.dead_lettered`, next message handled
- 8.3: OtherFailuresMarkTheProcessorFailed - asserts the log text, gauge 1, retries continue
- 8.4: SuccessClearsTheFailedGauge - asserts gauge back to 0
- 8.5: FailedProcessorDoesntBlockOthers - asserts the other processor handles new messages
- 8.6: HandlingRecordsTheLag - asserts `eventdriven.subscription.lag` recorded under the processor name
- extra: ConsumerWithNoMessagesDoesNothing - covers the empty-poll branch
- extra: BatchBoundaryKeepsOrder - covers more than 100 messages in one transaction

Rules for this step: write each failing test first, run tests through the Ogooreck MCP server's `ogooreck_test_run`, run `dotnet format` on the changed projects, and end with the CI-equivalent run from AGENTS.md (root solution in Release with the CI filter, then Marten.Integration.Tests). Build only what this step names and its criteria need. Do not add abstractions, options or features the spec does not list; if something can't be built as the spec says, stop and report it instead of inventing a solution. Use the names from the spec (consumer, processor, outbox, sweep, retry policy).
Lock timeout, back-off and poll interval use short configured values in tests. A stale owner is simulated by claiming ownership and dropping the connection without the graceful stop.
```

---

## Step 3. EF Core and Marten outboxes

```text
Use the `implement-step` skill.

What to build
`DbContextOutbox<TDbContext>` in `Core.EntityFramework` and `MartenOutbox` in `Core.Marten`, shaped like Wolverine's `IDbContextOutbox<TDbContext>`: the app changes `outbox.DbContext` or `outbox.Session`, calls `outbox.Publish(...)`, then `outbox.SaveChangesAndPublish()`. Messages are written in the same transaction (raw SQL for EF Core; `QueueSqlCommand` for Marten), and with publish-and-delete published after the commit. Both work with either style. DI extensions register them.

Context
- `Core.EntityFramework/Core.EntityFramework.csproj` and `Core.Marten/Core.Marten.csproj` reference `Core.PostgreSQL`.
- Step 1's outbox API (`Publish`, `Store`, `PublishStored`) is what the wrappers call.
- EF Core: begin a transaction on the context unless the app has one (`Database.CurrentTransaction`), `SaveChanges`, insert on `Database.GetDbConnection()` with the context's transaction, commit if it began it, then publish.
- Marten: `IDocumentSession.QueueSqlCommand` puts the insert in the session's batch and counts as work; `SaveChangesAsync`, then publish.
- Spec decisions to follow exactly: Outbox API (EF Core and Marten parts), Work added to existing operations, DI registration (adapter part).

Similar code
- Wolverine's `IDbContextOutbox<TDbContext>` usage in `outbox-libraries/findings.md`.
- `Core.EntityFramework.Tests/EntityFrameworkProjectionTests.cs` and `TestDbContext.cs` for EF Core tests on PostgreSQL.
- Step 2's `Core.Marten.Tests` setup.

Blocked by
Step 2

Acceptance criteria
- 11.1. GIVEN a `DbContextOutbox<TDbContext>` WHEN the app adds an entity to `outbox.DbContext`, calls `outbox.Publish` with a message for it and calls `outbox.SaveChangesAndPublish()` THEN the entity and the message row commit in one transaction.
- 11.2. GIVEN the same outbox WHEN saving the entity fails THEN no message row is stored, AND nothing is published.
- 11.3. GIVEN the app began its own transaction on `outbox.DbContext` WHEN it calls `SaveChangesAndPublish()` THEN the message rows are written in that transaction, AND with publish-and-delete they are published only after the app commits it.
- 11.4. GIVEN publish-and-delete WHEN `SaveChangesAndPublish()` commits THEN the bus receives the messages and their rows are deleted.
- 11.5. GIVEN the offset-based style WHEN `SaveChangesAndPublish()` commits THEN a registered processor handles the messages.
- 11.6. GIVEN the app calls `outbox.Publish` but only plain `DbContext.SaveChanges()` WHEN the context saves THEN no message row is stored, as with Wolverine, AND the README says to call `SaveChangesAndPublish()`.
- 12.1. GIVEN a `MartenOutbox` WHEN the app stores a document in `outbox.Session`, calls `outbox.Publish` with a message for it and calls `outbox.SaveChangesAndPublish()` THEN the document and the message row commit in one transaction.
- 12.2. GIVEN the same outbox WHEN saving fails THEN no message row is stored, AND nothing is published.
- 12.3. GIVEN the app published only messages and stored no documents WHEN it calls `SaveChangesAndPublish()` THEN the message rows are stored.
- 12.4. GIVEN publish-and-delete WHEN `SaveChangesAndPublish()` commits THEN the bus receives the messages and their rows are deleted.
- 12.5. GIVEN the offset-based style WHEN `SaveChangesAndPublish()` commits THEN a registered processor handles the messages.

Tests
- 11.1: DbContextOutboxCommitsEntityAndMessageTogether - asserts entity and message row both stored, one transaction id
- 11.2: FailedSaveStoresNoMessage - asserts no message row, bus empty
- 11.3: AppTransactionDelaysPublishingUntilItsCommit - asserts rows in the app's transaction, bus empty until commit, then received
- 11.4: DbContextOutboxPublishesAndDeletesAfterCommit - asserts bus received, rows gone
- 11.5: DbContextOutboxFeedsOffsetProcessors - asserts the processor handled the messages
- 11.6: PlainSaveChangesStoresNoMessages - asserts no message row after `SaveChanges()`
- 12.1: MartenOutboxCommitsDocumentAndMessageTogether - asserts document and row stored together
- 12.2: FailedMartenSaveStoresNoMessage - asserts no row, bus empty
- 12.3: MartenOutboxStoresMessagesWithoutDocuments - asserts rows stored
- 12.4: MartenOutboxPublishesAndDeletesAfterCommit - asserts bus received, rows gone
- 12.5: MartenOutboxFeedsOffsetProcessors - asserts the processor handled the messages
- extra: SaveChangesAndPublishWithNoMessagesOnlySaves - covers the empty branch for both wrappers
- extra: SecondSaveChangesAndPublishDoesntRepublish - covers clearing collected messages after a save

Rules for this step: write each failing test first, run tests through the Ogooreck MCP server's `ogooreck_test_run`, run `dotnet format` on the changed projects, and end with the CI-equivalent run from AGENTS.md (root solution in Release with the CI filter, then Marten.Integration.Tests). Build only what this step names and its criteria need. Do not add abstractions, options or features the spec does not list; if something can't be built as the spec says, stop and report it instead of inventing a solution. Use the names from the spec (consumer, processor, outbox, sweep, retry policy).
```

---

## Step 4. README

```text
Use the `implement-step` skill.

What to build
`Core.PostgreSQL/README.md`, following the `readme-writer` skill.

Context
- Code examples are copied from the tests of steps 1 to 3 (AGENTS.md: READMEs hold copied examples).
- Research to draw on: `outbox-libraries/findings.md`, `jvm-postgresql-event-store/findings.md`, `emmett-processor-locks/findings.md`, `blog-posts/findings.md`.
- The README also covers starting at the end and resetting a processor, says the offset-based log grows (partitioning or archiving left to the reader), and links the rebuild article for blue/green rebuilds (spec Further Notes, Out of Scope).
- Links: https://event-driven.io/en/checkpointing_message_processing/, https://event-driven.io/en/consumers_processors_in_emmett/, https://event-driven.io/en/rebuilding_event_driven_read_models/, https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/, https://event-driven.io/en/ordering_in_postgres_outbox/

Similar code
- `Sample/ECommerce/README.md` outbox section (style and depth), other Core READMEs if present.

Blocked by
Step 3

Acceptance criteria
- 13.1. GIVEN `Core.PostgreSQL/README.md` WHEN a developer reads it THEN it explains the consumer/processor split, the commit-order query and why it uses the transaction id, checkpointing in the handler's transaction, processor ownership, the publish-and-delete flow, the sweep and its retry policy, and the trade-offs between the two styles.
- 13.2. GIVEN the README WHEN a developer reads the comparison THEN it says how Wolverine, MassTransit and NServiceBus store, send, delete and recover outbox messages on PostgreSQL, and which style each is closer to.
- 13.3. GIVEN the README WHEN a developer looks for background THEN it links "Checkpointing the message processing", "Consumers, projectors, reactors and all that messaging jazz in Emmett", "Rebuilding event-driven read models", "Outbox, Inbox patterns and delivery guarantees explained" and "Ordering in the Postgres outbox" on event-driven.io.
- 13.4. GIVEN the README's code examples WHEN a developer compares them with the tests THEN they are copied from the tests and match them.

Tests
- 13.1 to 13.3: checked by reading the README against the spec; no code test.
- 13.4: each README code block matches a test it was copied from - checked by diffing each block with its test.

Rules for this step: documentation only; no application build needed (AGENTS.md Verification). Keep each paragraph on one line. Don't say "seam".
```
