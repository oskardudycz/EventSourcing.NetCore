# Q&A: Core.PostgreSQL with two outbox styles

Idea (verbatim): ok, I'd like to add example to this repo adding core.postgresql project that would import npgsql and showcase two style of outboxes, one like PostgreSQL event store in JVM e-commerce (so offet based), the other is transactional outbox serverless friendly like in Marten, that only publishes where it has to and deletes records without the ordering guarantee. Best would be if it's also on a similar structure like this PostgreSQL event store I mentioned. Could you check how Wolverine, MassTransit, NServiceBus does it and implement here those two examples?

## Q1. Research subagents

**Question:** Oskar, the brainstorm skill runs research in fresh-context subagents, and AGENTS.md says I must ask first. May I start three in parallel? (1) Wolverine, including how its Marten integration publishes outgoing messages and deletes them. (2) MassTransit's and NServiceBus's transactional outboxes on PostgreSQL. (3) The JVM PostgreSQLEventStore and PostgreSQLSubscription: their structure, SQL and tests, for the offset-based port. Each one writes its findings under specs/postgresql-outboxes/<topic>/ and keeps a progress.md there.

**Answer:** No subagents

## Note from Oskar (during research)

It'd be good if it was easily pluggable with EF, Marten etc. (so e.g. share connection with EF and tests showcased example of storing data with message)

## Q2. Scope of the offset-based outbox

**Question:** Oskar, the offset-based style in the JVM is a full event store: a `streams` table with optimistic version checks, `append_to_stream` and reads per stream, plus a poller that reads `messages` in commit order (transaction ID, then global position) from a checkpoint. For the .NET offset-based outbox, how much of that should Core.PostgreSQL port?

**Answer:** Outbox log only (Recommended)

## Q3. Publishing leftover rows in the publish-and-delete outbox

**Question:** Oskar, in the publish-and-delete outbox, the code that commits sends the messages right after the commit and deletes their rows once the bus accepts them. If the process dies between commit and send, rows stay behind. Wolverine recovers them with a background agent, NServiceBus waits for the broker to redeliver, and Wolverine's Serverless mode recovers nothing. How should leftover rows be published here?

**Answer:** Sweep method + hosted (Recommended)

## Q4. How EF Core and Marten plug in

**Question:** Oskar, both outboxes write their rows on the caller's NpgsqlConnection and transaction. The publish-and-delete one must also send right after the commit. How should EF Core and Marten plug in?

**Answer:** Npgsql API + adapters

## Q5. Where the adapters live

**Question:** Oskar, where should the EF Core interceptor and the Marten session listener live?

**Answer:** Existing Core projects (Recommended)

## Q6. Who reads the offset-based log

**Question:** Oskar, in the JVM, many named subscriptions read the same log, each from its own checkpoint (projections, forwarders, the saga). For the .NET offset-based outbox, who reads the `messages` log?

**Answer:** check e-commerce sample, the same way

Interpretation: the .NET e-commerce reads with Marten's async daemon: named subscriptions (`MartenEventPublisher` for all handlers, `shopping-carts-external` for one type), each with its own checkpoint, handing events to `MessageProcessor` handlers; forwarders publish to `IMessageBus`. Retry with back-off; after 3 attempts dead-letter permanent failures, otherwise mark failed and keep retrying. The offset-based outbox's readers follow this.

## Q7. Several instances of one subscription

**Question:** Oskar, the e-commerce apps can run several instances. If two instances run the same named subscription on the offset-based log, both publish every message. Marten's async daemon prevents that with a PostgreSQL advisory lock per projection or subscription. The JVM store assumes one instance. What should the .NET subscriptions do?

**Answer:** Advisory locks, check emmett

Research: see `emmett-processor-locks/findings.md`.

## Q8. Checkpoint and handler transaction

**Question:** Oskar, following Emmett, each subscription keeps its checkpoint and its ownership in one row of a processors table next to the log. When a handler writes to the same database (for example an EF Core or Marten projection), should the checkpoint be stored in the handler's transaction?

**Answer:** Same transaction (Recommended)

## Q9. Where the outboxes are shown in use

**Question:** Oskar, where should the two outboxes be shown in use?

**Answer:** Tests should be written as samples, and ofc readme also, se also my event-driven.io blog it's available locally, and I wrote about checkpointing and outbox

## Note from Oskar (during research)

use also emmett terminology consumer/processor please

Interpretation: a consumer polls the log and hands messages to processors; each processor has its own checkpoint and ownership row (Emmett's `emt_processors`). "Subscription" in earlier questions means processor.

Research: see `blog-posts/findings.md`.

## Q10. How a failing processor behaves

**Question:** Oskar, the .NET e-commerce and Emmett handle a failing processor differently. E-commerce (`MartenEventPublisher`) retries with back-off. After 3 attempts it dead-letters a permanent failure (unreadable message, non-transient PostgresException) and goes on. Any other failure marks it failed on the gauge and it keeps retrying. Emmett has the handler return ACK, SKIP or STOP, and a failing processor stops while the consumer keeps feeding the others. Which should the offset-based processors follow?

**Answer:** E-commerce rules (Recommended)

## Q11. Rows the bus keeps refusing in the publish-and-delete outbox

**Question:** Oskar, in the publish-and-delete outbox, the after-commit send runs once the data is already committed, so a send failure can't roll anything back. My plan: log the failure, keep the rows, and let the sweep publish them later. What should the sweep do with a message the bus keeps refusing (for example one it can't serialize or route)?

**Answer:** pass retry policy for that with attems e.g. or error with default 3 e.g.

Interpretation: the sweep takes a configurable retry policy that decides by the number of attempts and/or the error type; the default dead-letters a row after 3 failed attempts. A failed after-commit send is logged and leaves the rows for the sweep.

## Q12. Cleaning up the offset-based log

**Question:** Oskar, the offset-based log keeps every message, so processors can read from any position and a new processor can start from the beginning. The JVM store and Emmett never delete from it. Should Core.PostgreSQL clean it up?

**Answer:** Only the transactional outbox in Wolverine style deletes, the emmett-like, doesn't, also they should use the same structure table, showcasing just how different can do, also they should still return stream id (so entity id, or if  there's no then maybe just use random one).

## Q13. One table or two

**Question:** Oskar, both outboxes use the same table structure (stream_id, global_position, transaction_id, message_id, message_type, message_data, message_metadata, created). Each message carries the entity id as stream_id, or a random one if there is none. Should both outboxes write to one table, or to two tables with that structure?

**Answer:** I think that we may not need streams table right? But we need processors as in Emmett, right?

Reply: Yes to both. No `streams` table: Q2 dropped version checks, so `stream_id` is only a label (and no `stream_position`). The offset-based outbox needs a processors table as in Emmett (checkpoint, instance id, status, last_updated per processor). The publish-and-delete outbox needs no processors table: it has no checkpoint. The one-or-two-tables question is still open.

## Q14. One messages table or two

**Question:** Oskar, so the tables are: messages (stream_id, global_position, transaction_id, message_id, message_type, message_data, message_metadata, created) and processors (offset-based outbox only). Should the two outboxes share one messages table, or each get its own table with that structure?

**Answer:** I don't understand what you're asking

## Q15. Both outboxes in one database

**Question:** Oskar, take one app and one database that use both outboxes. The orders module stores `OrderPlaced` through the offset-based outbox, so processors read it in order. The emails module stores `SendWelcomeEmail` through the publish-and-delete outbox, so its row is deleted once the bus accepts it. If both rows sit in the same table, the processors also see `SendWelcomeEmail` rows that may be deleted under them, and the sweep must not delete `OrderPlaced`. Where do the two rows go?

**Answer:** One style per database

## Q16. Ready for the specification

**Question:** Oskar, are you ready for me to write the specification from the Q&A and the defaults listed above (IMessageBus target, MessageContext metadata, configurable schema created on start, interval polling, EventStoreObservations metrics, new Core.Marten.Tests)?

**Answer:** Write the spec

## Note from Oskar (during specification)

Read https://event-driven.io/en/checkpointing_message_processing/, https://event-driven.io/en/consumers_processors_in_emmett/, https://event-driven.io/en/rebuilding_event_driven_read_models/, https://event-driven.io/en/outbox_inbox_patterns_and_delivery_guarantees_explained/, https://event-driven.io/en/ordering_in_postgres_outbox/ and reference them in README

## Q17 (spec r1). Where the tests enter the code

**Question:** Oskar, here's how I'd test it, entering the code where an app uses it. Each test builds a .NET host with Core.PostgreSQL registered through its DI extension, a real PostgreSQL from PostgresContainerFixture (one schema per test class), and Core's InMemoryMessageBus with a handler that records what it receives. (1) Core.PostgreSQL.Tests: the app opens an NpgsqlConnection and transaction, inserts its own row, stores messages through the outbox, commits. Then the test checks what reached the bus, what the processors handled, and what's left in the tables. (2) Core.EntityFramework.Tests: the same scenarios through a DbContext and SaveChanges with the interceptor. (3) A new Core.Marten.Tests: the same through a Marten session and SaveChangesAsync with the listener. No Kafka or RabbitMQ in these tests. Does that match what you expect?

**Answer:** Yes, as described

## Q18 (spec r2). Rebuilding a processor

**Question:** Oskar, rebuilding (your 'Rebuilding event-driven read models' post) means resetting a processor's checkpoint and replaying the log. Should Core.PostgreSQL support that, and where does a new processor start?

**Answer:** Reset method + start option

## Q19 (spec r2). Sweep defaults

**Question:** Oskar, what defaults should the publish-and-delete sweep use? The grace period protects rows whose after-commit publish is still running.

**Answer:** like marten

Interpretation: Marten's outbox is Wolverine's durability agent. A row is recovered when its owner node is stale (`StaleNodeTimeout`, 1 minute), and the agent checks every `NodeReassignmentPollingTime` (5 seconds). So: grace period 1 minute, sweep interval 5 seconds.

## Q20 (spec r2). Attempt count storage

**Question:** Oskar, the sweep counts attempts per row (your retry policy answer), but both styles share one table structure. Where does the attempt count live?

**Answer:** Why do we need attempts stored? Isn't in memory enough? How Marten/Wolverine does it?

## Q21 (spec r2). How the app adds messages with EF Core

**Question:** Oskar, with EF Core, where does the app put the messages it wants stored on the next SaveChanges?

**Answer:** I think first, how Wolverine does it?

## Q22 (spec r2). Attempts in memory

**Question:** Oskar, for rows the bus refuses: follow Wolverine and keep attempts in memory? In serverless that only works if one sweep run retries a failing row up to the policy's limit (default 3) right away and then dead-letters it.

**Answer:** In memory, retry within one run (Recommended)

## Q23 (spec r2). EF Core API

**Question:** Oskar, for EF Core: follow Wolverine's `IDbContextOutbox<TDbContext>` instead of the SaveChanges interceptor we picked in Q4?

**Answer:** Wolverine style, raw SQL (Recommended)

Note: this replaces the SaveChanges interceptor and the Marten session listener from Q4. Q4's intent (adapters in Core.EntityFramework and Core.Marten that store and publish for the app) stays.

## Q24 (spec r3). Default retry policy after 3 attempts

**Question:** Oskar, my review of the spec found a gap. With attempts in memory, a broker that's down for a minute fails 3 quick retries in one run. Under a plain 'dead-letter after 3' default, every message committed during the outage would be dead-lettered. The e-commerce rules dead-letter only permanent failures and keep retrying transient ones. What should the default retry policy do after 3 failed attempts in one run?

**Answer:** What wolverine does?

Reply: Wolverine never dead-letters by default. Without a matching sending failure policy, the sending agent retries and trips its circuit breaker; the rows stay in the outbox until sending resumes. Dead-lettering happens only through explicit rules per exception type, such as `OnException<TimeoutException>().RetryTimes(3).Then.MoveToErrorQueue()`. Following Wolverine (memory: follow the reference when it settles a choice): the default retries 3 times within one run and then leaves the rows for the next sweep; only a rule matching the error dead-letters.


## Q25 (after plan r2)

**Question:** The sweep defaults (1 minute grace period, 5 seconds sweep interval) are my reading of "like Marten". Keep them?

**Answer:** "this should be default, but configurable"

Applied to spec criterion 10.9 and plan step 1.

## Q26 (after plan r2)

**Question:** For the sweep, `for update skip locked` (MassTransit) or a grace period (adapted from Wolverine's `StaleNodeTimeout`)? Discussed performance: locking in `PublishStored()` keeps a transaction and connection open during the broker call; a grace period costs one delete.

**Answer:** "Then do with grace period. and no for update dkip locked"

Applied: the sweep takes rows older than the grace period without locking them. Criterion 10.3 (concurrent sweeps publish each row once) removed; duplicates from overlapping sweeps added to Out of Scope.

Follow-up (spec r4): "What's the danger with no skip locked?" Answer given: duplicates when sweeps overlap, routine with the hosted sweep on several instances. Then "can we have a toggle which one?" Choices: "All three" (none, advisory lock, row locks). Default: Oskar asked how Wolverine keeps hosted recovery from duplicating. Wolverine elects a leader through a session advisory lock, and the leader assigns each database's durability agent to exactly one node, so only one node recovers rows. Following Wolverine: default is one sweep at a time through an advisory lock. Criterion 10.3 restored for the default, 10.3a/10.3b added, Out of Scope line removed.

Follow-up (spec r5): "yes, I'm fine grouping it as much as I can, Imho update skip locked is the safest as default as it should work anywhere pg bouncer, aws rds proxy etc. Right?" Applied: default sweep locking is row locks (`for update skip locked`); one sweep at a time (advisory lock) and none stay as options. Steps stay grouped: step 3 is not split, step 2 creates Core.Marten.Tests.

## Q25 (after implementation). EF Core and Marten API, reversing Q23

**Question:** Oskar, "Call `SaveChangesAndPublish`, not `DbContext.SaveChanges` ... this is weird, why cannot it be transparent?" Proposal: make plain `SaveChangesAsync` store and publish the messages, replacing the `DbContextOutbox` and `MartenOutbox` wrappers.

**Answer:** Yes, the transparent version.

Note: this reverses Q23. EF Core uses a scoped interceptor (no EF mapping, so Core.PostgreSQL still owns the table and one DbContext can use any schema); Marten uses a scoped session factory with a listener, as Wolverine's `OutboxedSessionFactory` does.

