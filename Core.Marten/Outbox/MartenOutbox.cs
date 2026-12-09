using Core.PostgreSQL;
using Marten;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Marten.Outbox;

public class MartenOutbox(IDocumentSession session, PostgreSQLOutbox outbox)
{
    public IDocumentSession Session => session;

    public void Publish(object message, string? streamId = null)
    {
        outbox.Publish(message, streamId);
        outbox.Store((sql, values) => session.QueueSqlCommand(sql, values));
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
