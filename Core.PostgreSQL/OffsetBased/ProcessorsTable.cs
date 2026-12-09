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

public class ProcessorsTable(string schema, TimeProvider clock)
{
    private string Messages => $"\"{schema}\".messages";

    private string Processors => $"\"{schema}\".processors";

    private string DeadLetters => $"\"{schema}\".dead_letters";

    public async Task<Checkpoint?> Claim(
        NpgsqlDataSource dataSource,
        string processor,
        string instanceId,
        ProcessorStart start,
        TimeSpan lockTimeout,
        CancellationToken ct
    )
    {
        var startAt = start == ProcessorStart.End ? await LastCommitted(dataSource, ct).ConfigureAwait(false) : Checkpoint.Beginning;

        await using var command = dataSource.CreateCommand(
            $"""
             with claim as (select pg_try_advisory_xact_lock(hashtext($1)) as acquired)
             insert into {Processors}(processor_id, status, instance_id, last_transaction_id, last_global_position, last_updated)
             select $1, 'running', $2, $3, $4, $5 from claim where acquired
             on conflict (processor_id) do update
                 set status = 'running', instance_id = excluded.instance_id, last_updated = excluded.last_updated
                 where {Processors}.instance_id = excluded.instance_id
                    or {Processors}.status = 'stopped'
                    or {Processors}.last_updated < $6
             returning last_transaction_id, last_global_position
             """
        );
        command.Parameters.Add(new NpgsqlParameter { Value = processor });
        command.Parameters.Add(new NpgsqlParameter { Value = instanceId });
        command.Parameters.Add(new NpgsqlParameter { Value = startAt.TransactionId, NpgsqlDbType = NpgsqlDbType.Xid8 });
        command.Parameters.Add(new NpgsqlParameter { Value = startAt.GlobalPosition });
        var now = clock.GetUtcNow();
        command.Parameters.Add(new NpgsqlParameter { Value = now });
        command.Parameters.Add(new NpgsqlParameter { Value = now - lockTimeout });

        return await ReadCheckpoint(command, ct).ConfigureAwait(false);
    }

    public async Task<Checkpoint?> Heartbeat(NpgsqlDataSource dataSource, string processor, string instanceId,
        CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"""
             update {Processors} set last_updated = $3
             where processor_id = $1 and instance_id = $2 and status = 'running'
             returning last_transaction_id, last_global_position
             """
        );
        command.Parameters.Add(new NpgsqlParameter { Value = processor });
        command.Parameters.Add(new NpgsqlParameter { Value = instanceId });
        command.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });

        return await ReadCheckpoint(command, ct).ConfigureAwait(false);
    }

    public async Task Store(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        string processor,
        string instanceId,
        Checkpoint expected,
        Checkpoint next,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            $"""
             update {Processors}
             set last_transaction_id = $3, last_global_position = $4, last_updated = $7
             where processor_id = $1 and instance_id = $2 and last_transaction_id = $5 and last_global_position = $6
             """,
            connection,
            transaction
        );
        command.Parameters.Add(new NpgsqlParameter { Value = processor });
        command.Parameters.Add(new NpgsqlParameter { Value = instanceId });
        command.Parameters.Add(new NpgsqlParameter { Value = next.TransactionId, NpgsqlDbType = NpgsqlDbType.Xid8 });
        command.Parameters.Add(new NpgsqlParameter { Value = next.GlobalPosition });
        command.Parameters.Add(new NpgsqlParameter { Value = expected.TransactionId, NpgsqlDbType = NpgsqlDbType.Xid8 });
        command.Parameters.Add(new NpgsqlParameter { Value = expected.GlobalPosition });
        command.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });

        if (await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false) == 0)
            throw new CheckpointMovedException(processor);
    }

    public async Task Release(NpgsqlDataSource dataSource, string processor, string instanceId, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"update {Processors} set status = 'stopped', instance_id = 'unknown', last_updated = $3 where processor_id = $1 and instance_id = $2"
        );
        command.Parameters.Add(new NpgsqlParameter { Value = processor });
        command.Parameters.Add(new NpgsqlParameter { Value = instanceId });
        command.Parameters.Add(new NpgsqlParameter { Value = clock.GetUtcNow() });
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task Reset(NpgsqlDataSource dataSource, string processor, long? toGlobalPosition, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"""
             update {Processors}
             set (last_transaction_id, last_global_position) =
                 (select coalesce(max(transaction_id), '0'::xid8), coalesce(max(global_position), 0)
                  from {Messages} where global_position = $2)
             where processor_id = $1
             """
        );
        command.Parameters.Add(new NpgsqlParameter { Value = processor });
        command.Parameters.Add(new NpgsqlParameter { Value = toGlobalPosition ?? 0L });
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StoredMessage>> Poll(NpgsqlDataSource dataSource, Checkpoint after, int batchSize,
        CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"""
             select stream_id, message_id, message_type, message_data::text, message_metadata::text,
                    transaction_id, global_position, created
             from {Messages}
             where (transaction_id, global_position) > ($1, $2)
               and transaction_id < pg_snapshot_xmin(pg_current_snapshot())
             order by transaction_id, global_position
             limit $3
             """
        );
        command.Parameters.Add(new NpgsqlParameter { Value = after.TransactionId, NpgsqlDbType = NpgsqlDbType.Xid8 });
        command.Parameters.Add(new NpgsqlParameter { Value = after.GlobalPosition });
        command.Parameters.Add(new NpgsqlParameter { Value = batchSize });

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
                    message_data, message_metadata, created, $2, $3
             from {Messages} where global_position = $1
             """,
            connection,
            transaction
        );
        command.Parameters.Add(new NpgsqlParameter { Value = globalPosition });
        command.Parameters.Add(new NpgsqlParameter { Value = processor });
        command.Parameters.Add(new NpgsqlParameter { Value = reason });
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<Checkpoint> LastCommitted(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"select transaction_id, global_position from {Messages} order by transaction_id desc, global_position desc limit 1"
        );
        return await ReadCheckpoint(command, ct).ConfigureAwait(false) ?? Checkpoint.Beginning;
    }

    public async Task<bool> HasWritersInProgress(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            "select exists(select 1 from pg_locks where relation = to_regclass($1) and mode = 'RowExclusiveLock' and pid <> pg_backend_pid())"
        );
        command.Parameters.Add(new NpgsqlParameter { Value = Messages });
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
