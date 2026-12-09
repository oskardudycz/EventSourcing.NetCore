using Core.PostgreSQL;
using Marten;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Marten.Outbox;

public class MartenOutbox(IDocumentSession session, PostgreSQLOutbox outbox, OutboxTable table, TimeProvider clock)
{
    public IDocumentSession Session => session;

    public void Publish(object message, string? streamId = null)
    {
        outbox.Publish(message, streamId);

        foreach (var row in outbox.TakeForStoring())
            session.QueueSqlCommand(
                table.InsertSql('?'),
                row.StreamId,
                row.MessageId,
                row.MessageType,
                row.Data,
                row.Metadata,
                clock.GetUtcNow()
            );
    }

    public async Task SaveChangesAndPublish(CancellationToken ct = default)
    {
        await session.SaveChangesAsync(ct).ConfigureAwait(false);
        await outbox.PublishStored(ct).ConfigureAwait(false);
    }
}

public static class OutboxConfig
{
    public static IServiceCollection AddMartenOutbox(this IServiceCollection services) =>
        services.AddScoped<MartenOutbox>();
}
