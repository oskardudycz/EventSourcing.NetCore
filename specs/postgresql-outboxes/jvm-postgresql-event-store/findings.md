# JVM PostgreSQLEventStore (EventSourcing.JVM/samples/e-commerce)

Files: `core/eventstore/postgresql/PostgreSQLEventStore.java` (523 lines), `PostgreSQLSubscription.java` (187), tests `PostgreSQLEventStoreTests.java` (329, extends shared `DurableEventStoreTests`).

- Schema created in code on start: `streams(stream_id, stream_position, stream_type)`, sequence `global_message_position`, `messages(stream_id, stream_position, global_position, transaction_id xid8, message_id, message_kind, message_type, message_schema_version, message_data jsonb, message_metadata jsonb, created)`, index `(transaction_id, global_position)`.
- Append is one call of plpgsql `append_to_stream(...)`: optimistic check on `streams` by expected kind (`no_stream`, `at`, `stream_exists`, `any`), then one insert of all events with `pg_current_xact_id()`. Returns success, stream position, global positions, transaction id.
- Subscription polls every `pollInterval` (single scheduled thread), batch 100: `where transaction_id < pg_snapshot_xmin(pg_current_snapshot()) and (transaction_id, global_position) > (?, ?) order by transaction_id, global_position`. This never skips a transaction that commits late.
- Checkpoint = (transaction id, global position), stored per subscription in `processor_checkpoints`; handler and checkpoint run in one transaction (`checkpoints.handle`). Back-off on failure, dead-letter after N attempts for permanent failures.
- Tests worth porting: event of a transaction that commits last is not skipped; parallel appends to two streams; three events = one stream row + three message rows; failed version check writes no rows; subscription handles its type after many events of other types.
