using Core.Messaging;
using Core.PostgreSQL.PublishAndDelete;
using Npgsql;

namespace Core.PostgreSQL;

public class PostgreSQLOutbox(
    MessageSerializer serializer,
    OutboxTable table,
    NpgsqlDataSource dataSource,
    TimeProvider clock,
    OutboxPublisher? publisher = null
)
{
    private readonly List<(OutboxMessage Row, object Message)> published = [];
    private readonly List<(OutboxMessage Row, object Message)> stored = [];
    private Action<string, object[]>? queueOnPublish;

    public bool HasMessages => published.Count > 0;

    public void Publish(object message, string? streamId = null)
    {
        published.Add((OutboxMessage.From(serializer, message, streamId), message));
        if (queueOnPublish != null)
            Store(queueOnPublish);
    }

    public void StoreOnPublish(Action<string, object[]> queueSqlCommand)
    {
        queueOnPublish = queueSqlCommand;
        Store(queueSqlCommand);
    }

    public Task Store(NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken ct = default) =>
        table.Insert(connection, transaction, TakeForStoring(), clock.GetUtcNow(), ct);

    private void Store(Action<string, object[]> queueSqlCommand)
    {
        var created = clock.GetUtcNow();
        foreach (var row in TakeForStoring())
        {
            var (sql, values) = table.InsertCommand(row, created);
            queueSqlCommand(sql, values);
        }
    }

    public async Task PublishStored(CancellationToken ct = default)
    {
        var toPublish = stored.ToList();
        stored.Clear();

        if (publisher == null || toPublish.Count == 0)
            return;

        var committed = await table.Existing(dataSource, toPublish.Select(each => each.Row.MessageId).ToArray(), ct)
            .ConfigureAwait(false);

        await using var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        var published = new List<Guid>();
        foreach (var (row, message) in toPublish.Where(each => committed.Contains(each.Row.MessageId)))
            if (await publisher.PublishCommitted(row, message, connection, ct).ConfigureAwait(false))
                published.Add(row.MessageId);

        await table.Delete(connection, null, published, ct).ConfigureAwait(false);
    }

    private IReadOnlyList<OutboxMessage> TakeForStoring()
    {
        var rows = published.Select(each => each.Row).ToList();
        stored.AddRange(published);
        published.Clear();
        return rows;
    }
}
