using Npgsql;
using NpgsqlTypes;

namespace Core.PostgreSQL.OffsetBased;

public record struct Checkpoint(ulong TransactionId, long GlobalPosition): IComparable<Checkpoint>
{
    public static readonly Checkpoint Beginning = new(0, 0);

    public int CompareTo(Checkpoint other) =>
        (TransactionId, GlobalPosition).CompareTo((other.TransactionId, other.GlobalPosition));
}

public record StoredMessage(OutboxMessage Message, Checkpoint Checkpoint, DateTimeOffset Created);

public class CheckpointMovedException(string processor)
    : Exception($"The checkpoint of processor '{processor}' was moved by someone else");

public class ProcessorsTable(string schema, NpgsqlDataSource dataSource, string instanceId, TimeProvider clock)
{
    private string Messages => $"\"{schema}\".messages";

    private string Processors => $"\"{schema}\".processors";

    private string DeadLetters => $"\"{schema}\".dead_letters";

    public async Task<Checkpoint?> Claim(string processor, ProcessorStart start, TimeSpan lockTimeout, CancellationToken ct)
    {
        var startAt = start == ProcessorStart.End
            ? await LastCommitted(ct).ConfigureAwait(false)
            : Checkpoint.Beginning;
        var now = clock.GetUtcNow();

        await using var command = dataSource.CreateCommand(
            $"""
             with claim as (
                 select pg_try_advisory_xact_lock(hashtext(@lock_name)) as acquired
             )
             insert into {Processors}(processor_id, status, instance_id, last_transaction_id, last_global_position, last_updated)
             select @processor, 'running', @instance_id, @start_transaction_id, @start_global_position, @now
             from claim
             where acquired
             on conflict (processor_id) do update
             set status = 'running',
                 instance_id = excluded.instance_id,
                 last_updated = excluded.last_updated
             where {Processors}.instance_id = excluded.instance_id
                or {Processors}.status = 'stopped'
                or {Processors}.last_updated < @stale_before
             returning last_transaction_id, last_global_position
             """
        );
        command.Parameters.Add(new("lock_name", $"{schema}.{processor}"));
        command.Parameters.Add(new("processor", processor));
        command.Parameters.Add(new("instance_id", instanceId));
        command.Parameters.Add(new("start_transaction_id", NpgsqlDbType.Xid8) { Value = startAt.TransactionId });
        command.Parameters.Add(new("start_global_position", startAt.GlobalPosition));
        command.Parameters.Add(new("now", now));
        command.Parameters.Add(new("stale_before", now - lockTimeout));

        return await ReadCheckpoint(command, ct).ConfigureAwait(false);
    }

    public async Task<Checkpoint?> Heartbeat(string processor, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"""
             update {Processors}
             set last_updated = @now
             where processor_id = @processor
               and instance_id = @instance_id
               and status = 'running'
             returning last_transaction_id, last_global_position
             """
        );
        command.Parameters.Add(new("processor", processor));
        command.Parameters.Add(new("instance_id", instanceId));
        command.Parameters.Add(new("now", clock.GetUtcNow()));

        return await ReadCheckpoint(command, ct).ConfigureAwait(false);
    }

    public async Task Store(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string processor,
        Checkpoint expected,
        Checkpoint next,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            $"""
             update {Processors}
             set last_transaction_id = @next_transaction_id,
                 last_global_position = @next_global_position,
                 last_updated = @now
             where processor_id = @processor
               and instance_id = @instance_id
               and last_transaction_id = @expected_transaction_id
               and last_global_position = @expected_global_position
             """,
            connection,
            transaction
        );
        command.Parameters.Add(new("processor", processor));
        command.Parameters.Add(new("instance_id", instanceId));
        command.Parameters.Add(new("next_transaction_id", NpgsqlDbType.Xid8) { Value = next.TransactionId });
        command.Parameters.Add(new("next_global_position", next.GlobalPosition));
        command.Parameters.Add(new("expected_transaction_id", NpgsqlDbType.Xid8) { Value = expected.TransactionId });
        command.Parameters.Add(new("expected_global_position", expected.GlobalPosition));
        command.Parameters.Add(new("now", clock.GetUtcNow()));

        if (await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 0)
            throw new CheckpointMovedException(processor);
    }

    public async Task Release(string processor, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"""
             update {Processors}
             set status = 'stopped',
                 instance_id = 'unknown',
                 last_updated = @now
             where processor_id = @processor
               and instance_id = @instance_id
             """
        );
        command.Parameters.Add(new("processor", processor));
        command.Parameters.Add(new("instance_id", instanceId));
        command.Parameters.Add(new("now", clock.GetUtcNow()));
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task Reset(string processor, long? toGlobalPosition, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"""
             update {Processors}
             set (last_transaction_id, last_global_position) = (
                 select coalesce(max(transaction_id), '0'::xid8), coalesce(max(global_position), 0)
                 from {Messages}
                 where global_position = @global_position
             )
             where processor_id = @processor
             """
        );
        command.Parameters.Add(new("processor", processor));
        command.Parameters.Add(new("global_position", toGlobalPosition ?? 0L));
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StoredMessage>> Poll(Checkpoint after, int batchSize, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"""
             select stream_id, message_id, message_type, message_data::text, message_metadata::text,
                    transaction_id, global_position, created
             from {Messages}
             where (transaction_id, global_position) > (@after_transaction_id, @after_global_position)
               and transaction_id < pg_snapshot_xmin(pg_current_snapshot())
             order by transaction_id, global_position
             limit @batch_size
             """
        );
        command.Parameters.Add(new("after_transaction_id", NpgsqlDbType.Xid8) { Value = after.TransactionId });
        command.Parameters.Add(new("after_global_position", after.GlobalPosition));
        command.Parameters.Add(new("batch_size", batchSize));

        var messages = new List<StoredMessage>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
            messages.Add(new StoredMessage(
                new OutboxMessage(
                    reader.GetString(0),
                    reader.GetGuid(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4)
                ),
                new Checkpoint(await reader.GetFieldValueAsync<ulong>(5, ct).ConfigureAwait(false), reader.GetInt64(6)),
                await reader.GetFieldValueAsync<DateTimeOffset>(7, ct).ConfigureAwait(false)
            ));

        return messages;
    }

    public async Task DeadLetter(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        long globalPosition,
        string processor,
        string reason,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            $"""
             insert into {DeadLetters}(stream_id, global_position, transaction_id, message_id, message_type,
                                       message_data, message_metadata, created, processor, reason)
             select stream_id, global_position, transaction_id, message_id, message_type,
                    message_data, message_metadata, created, @processor, @reason
             from {Messages}
             where global_position = @global_position
             """,
            connection,
            transaction
        );
        command.Parameters.Add(new("global_position", globalPosition));
        command.Parameters.Add(new("processor", processor));
        command.Parameters.Add(new("reason", reason));
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<Checkpoint> LastCommitted(CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"""
             select transaction_id, global_position
             from {Messages}
             order by transaction_id desc, global_position desc
             limit 1
             """
        );
        return await ReadCheckpoint(command, ct).ConfigureAwait(false) ?? Checkpoint.Beginning;
    }

    public async Task<bool> HasWritersInProgress(CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            """
            select exists(
                select 1
                from pg_locks
                where relation = to_regclass(@messages_table)
                  and mode = 'RowExclusiveLock'
                  and pid <> pg_backend_pid()
            )
            """
        );
        command.Parameters.Add(new("messages_table", Messages));
        return (bool)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false))!;
    }

    private static async Task<Checkpoint?> ReadCheckpoint(NpgsqlCommand command, CancellationToken ct)
    {
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (!await reader.ReadAsync(ct).ConfigureAwait(false))
            return null;

        return new Checkpoint(await reader.GetFieldValueAsync<ulong>(0, ct).ConfigureAwait(false), reader.GetInt64(1));
    }
}
