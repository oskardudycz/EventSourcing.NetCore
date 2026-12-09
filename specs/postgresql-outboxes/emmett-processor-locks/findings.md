# Emmett PostgreSQL processor locks (../emmett/src/packages/emmett-postgresql)

Files: `src/eventStore/schema/processors/processorsLocks.ts`, `src/eventStore/projections/locks/tryAcquireProcessorLock.ts`, `postgreSQLProcessorLock.ts`, `src/eventStore/schema/storeProcessorCheckpoint.ts`, `schema/tables.ts`; tests `projections/locks/postgreSQLProcessorLock.int.spec.ts`.

- Table `emt_processors(processor_id, partition, version, status 'running'|'stopped', processor_instance_id, last_processed_checkpoint, last_processed_transaction_id xid8, created_at, last_updated)`, primary key (processor_id, partition, version). The checkpoint and the ownership live in the same row.
- Lock key: `hashText("<partition>:<processorId>:<version>")` to a bigint.
- `emt_try_acquire_processor_lock(lock_key, processor_id, version, partition, instance_id, ..., lock_timeout_seconds = 300)`: takes `pg_try_advisory_xact_lock(lock_key)` (transaction-scoped, only guards the claim), then upserts the row as `running` for this instance only if the row is owned by this instance, unowned (`unknown`), `stopped`, or `last_updated` is older than the timeout. Returns `acquired` and the stored checkpoint.
- `emt_release_processor_lock(...)`: sets `stopped` and instance `unknown` if this instance still owns it, then `pg_advisory_unlock`. Reports `released` or `taken_over`.
- `store_processor_checkpoint(...)`: compare-and-set on the previous checkpoint; also refreshes `last_updated`, which acts as the heartbeat. Return codes: 1 stored, 0 same position already, 2 mismatch, 3 another process is ahead.
- So a crashed instance blocks the processor until its row is older than the timeout; a stopped one releases it at once. Ownership survives connection loss because it is a row, not a session lock.
