using Core.PostgreSQL;
using Marten;
using Marten.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Marten.Outbox;

public class OutboxSessionFactory(IDocumentStore store, PostgreSQLOutbox outbox): ISessionFactory
{
    public IQuerySession QuerySession() => store.QuerySession();

    public IDocumentSession OpenSession()
    {
        var session = store.LightweightSession(new SessionOptions { Listeners = { new OutboxListener(outbox) } });
        outbox.StoreOnPublish((sql, values) => session.QueueSqlCommand(sql, values));
        return session;
    }
}

public class OutboxListener(PostgreSQLOutbox outbox): DocumentSessionListenerBase
{
    public override Task AfterCommitAsync(IDocumentSession session, IChangeSet commit, CancellationToken ct) =>
        outbox.PublishStored(ct);
}

public static class OutboxConfig
{
    public static MartenServiceCollectionExtensions.MartenConfigurationExpression UseOutbox(
        this MartenServiceCollectionExtensions.MartenConfigurationExpression marten
    ) =>
        marten.BuildSessionsWith<OutboxSessionFactory>(ServiceLifetime.Scoped);
}
