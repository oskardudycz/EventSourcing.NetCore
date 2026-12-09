# Oskar's event-driven.io posts on outbox, consumers and checkpointing (../event-driven.io/content/posts)

## Consumers, projectors, reactors and all that messaging jazz in Emmett (2025-12-01--consumers_processors_in_emmett)

- Consumer: gets messages from a source and forwards them to all registered processors. Kept "as dumb as possible": connect, poll a batch, forward, repeat. No business logic, no checkpoint state. Batch size belongs to the consumer (PostgreSQL: about 100 rows).
- Processor: processing logic, checkpointing, error handling, idempotency, backpressure. Archetypes: projectors (read models), reactors (side effects), workflows, custom processors; forwarders and webhooks later.
- Resilience: a failing processor stops only itself; the consumer keeps feeding the others and stops when all its processors are inactive. A handler returns ACK (go on), SKIP (poison message, move on) or STOP (stop this processor).
- Processors own their checkpoints. On start the consumer asks every processor for its last position and polls from the earliest one; processors skip what they already handled. Group processors with a similar pace on one consumer.
- PostgreSQL sequence gaps must be handled by the store (links to the ordering post).

## Checkpointing the message processing (2025-12-08--checkpointing_message_processing)

- Outbox table: `position` identity, `transaction_id xid8`, `message_id`, `message_type`, `data jsonb`, `scheduled`.
- Poll: `where ((transaction_id = last_tx and position > last_pos) or transaction_id > last_tx) and transaction_id < pg_snapshot_xmin(pg_current_snapshot()) order by transaction_id, position limit 100`.
- Start position: beginning, end, or the stored checkpoint.
- `processor_checkpoints(processor_id, last_processed_position, last_processed_transaction_id)` and `store_processor_checkpoint(processor_id, position, expected_position, transaction_id)` returning 1 stored, 0 already at that position (idempotent), 2 / 3 mismatch (another instance ahead, or older).
- Batch handling: run handlers and store the checkpoint in one transaction; commit only if the store succeeded, otherwise roll back. The expected-position check gives idempotency and detects a competing instance with the same processor id.

## Ordering in the Postgres outbox (2022-10-28--ordering_in_postgres_outbox)

- A sequence number is taken before commit, so a later transaction can commit with a lower number and a poller reading by position alone skips it. Fix: store `pg_current_xact_id()` and read only rows of transactions older than `pg_snapshot_xmin(pg_current_snapshot())`, ordered by transaction id then position. Same approach as the JVM store.

## Outbox, Inbox patterns and delivery guarantees explained (2020-12-30)

- Background for the README: why storing the message with the state in one transaction gives at-least-once delivery, and why receivers must deduplicate.

## Rebuilding event-driven read models (2026-01-05--rebuilding_event_driven_read_models)

- Rebuild = reset a processor's checkpoint (for example to the beginning) and process the log again: in place (truncate, then catch up) or blue/green (new read model alongside, switch when it caught up).
- Concurrency: several instances or rebuild workers must not process the same projection. PostgreSQL row locks serialize appends; advisory locks (`pg_try_advisory_xact_lock[_shared]` on `('x' || substr(md5(name:version), 1, 16))::bit(64)::bigint`) do not.
- Advisory locks alone are not enough: a session lock goes away with the connection, so a crashed rebuild lets others in mid-way. Emmett's hybrid: advisory lock plus a persisted status/ownership row (`emt_projections.status`, `emt_processors.processor_instance_id`), and the processor row keeps the checkpoint so a restarted worker resumes.

## Outbox, Inbox patterns and delivery guarantees explained (2020-12-30) — details

- At-most-once, at-least-once, exactly-once (= at-least-once + idempotency). The outbox stores the message with the entity in one unit of work and gives at-least-once; receivers deduplicate by message id.
- Polling variants: mark rows processed, or keep rows and track `LastProcessedEventNumber` per consumer (one-row update, competing consumers via advisory locks, partitioning, several consumers). The second is the offset-based style here.
