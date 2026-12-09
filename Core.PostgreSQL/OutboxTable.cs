using Npgsql;
using NpgsqlTypes;

namespace Core.PostgreSQL;

public class OutboxTable(string schema)
{
    public string Schema => schema;

    private string Messages => $"\"{schema}\".messages";

    private string DeadLetters => $"\"{schema}\".dead_letters";

    public async Task Create(NpgsqlDataSource dataSource, bool withProcessors, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(CreateScript(withProcessors));
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public string CreateScript(bool withProcessors) =>
        $"""
             create schema if not exists "{schema}";

             create sequence if not exists "{schema}".messages_global_position;

             create table if not exists {Messages}(
                 stream_id text not null,
                 global_position bigint not null default nextval('"{schema}".messages_global_position') primary key,
                 transaction_id xid8 not null default pg_current_xact_id(),
                 message_id uuid not null unique,
                 message_type text not null,
                 message_data jsonb not null,
                 message_metadata jsonb not null,
                 created timestamptz not null default now()
             );

             create index if not exists messages_commit_order on {Messages}(transaction_id, global_position);

             create table if not exists {DeadLetters}(
                 stream_id text not null,
                 global_position bigint not null,
                 transaction_id xid8 not null,
                 message_id uuid not null,
                 message_type text not null,
                 message_data jsonb not null,
                 message_metadata jsonb not null,
                 created timestamptz not null,
                 processor text not null,
                 reason text not null,
                 dead_lettered timestamptz not null default now()
             );
             """
            + (withProcessors
                ? $"""

                   create table if not exists "{schema}".processors(
                       processor_id text not null primary key,
                       status text not null,
                       instance_id text not null,
                       last_transaction_id xid8 not null,
                       last_global_position bigint not null,
                       created timestamptz not null default now(),
                       last_updated timestamptz not null default now()
                   );
                   """
                : "");

    public (string Sql, object[] Values) InsertCommand(OutboxMessage message, DateTimeOffset created) =>
    (
        $"""
         insert into {Messages}(stream_id, message_id, message_type, message_data, message_metadata, created)
         values (?, ?, ?, ?::jsonb, ?::jsonb, ?)
         """,
        [message.StreamId, message.MessageId, message.MessageType, message.Data, message.Metadata, created]
    );

    public async Task Insert(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        IReadOnlyList<OutboxMessage> messages,
        DateTimeOffset created,
        CancellationToken ct
    )
    {
        if (messages.Count == 0)
            return;

        await using var batch = new NpgsqlBatch(connection, transaction);
        foreach (var message in messages)
            batch.BatchCommands.Add(new NpgsqlBatchCommand(
                $"""
                 insert into {Messages}(stream_id, message_id, message_type, message_data, message_metadata, created)
                 values (@stream_id, @message_id, @message_type, @message_data, @message_metadata, @created)
                 """
            )
            {
                Parameters =
                {
                    new("stream_id", message.StreamId),
                    new("message_id", message.MessageId),
                    new("message_type", message.MessageType),
                    new("message_data", NpgsqlDbType.Jsonb) { Value = message.Data },
                    new("message_metadata", NpgsqlDbType.Jsonb) { Value = message.Metadata },
                    new("created", created)
                }
            });

        await batch.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlySet<Guid>> Existing(NpgsqlDataSource dataSource, Guid[] messageIds, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(
            $"""
             select message_id
             from {Messages}
             where message_id = any(@message_ids)
             """
        );
        command.Parameters.Add(new("message_ids", messageIds));

        var existing = new HashSet<Guid>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
            existing.Add(reader.GetGuid(0));

        return existing;
    }

    public async Task<IReadOnlyList<OutboxMessage>> Leftovers(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        DateTimeOffset createdUpTo,
        int batchSize,
        bool lockRows,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            $"""
             select stream_id, message_id, message_type, message_data::text, message_metadata::text
             from {Messages}
             where created <= @created_up_to
             order by global_position
             limit @batch_size
             {(lockRows ? "for update skip locked" : "")}
             """,
            connection,
            transaction
        );
        command.Parameters.Add(new("created_up_to", createdUpTo));
        command.Parameters.Add(new("batch_size", batchSize));

        var messages = new List<OutboxMessage>();
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
            messages.Add(new OutboxMessage(
                reader.GetString(0),
                reader.GetGuid(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4)
            ));

        return messages;
    }

    public async Task Delete(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        IReadOnlyCollection<Guid> messageIds,
        CancellationToken ct
    )
    {
        if (messageIds.Count == 0)
            return;

        await using var command = new NpgsqlCommand(
            $"""
             delete from {Messages}
             where message_id = any(@message_ids)
             """,
            connection,
            transaction
        );
        command.Parameters.Add(new("message_ids", messageIds.ToArray()));
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task DeadLetter(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        Guid messageId,
        string processor,
        string reason,
        CancellationToken ct
    )
    {
        await using var command = new NpgsqlCommand(
            $"""
             with moved as (
                 delete from {Messages}
                 where message_id = @message_id
                 returning *
             )
             insert into {DeadLetters}(stream_id, global_position, transaction_id, message_id, message_type,
                                       message_data, message_metadata, created, processor, reason)
             select stream_id, global_position, transaction_id, message_id, message_type,
                    message_data, message_metadata, created, @processor, @reason
             from moved
             """,
            connection,
            transaction
        );
        command.Parameters.Add(new("message_id", messageId));
        command.Parameters.Add(new("processor", processor));
        command.Parameters.Add(new("reason", reason));
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
