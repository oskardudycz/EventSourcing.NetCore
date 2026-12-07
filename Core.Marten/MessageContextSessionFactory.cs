using Core.Messaging;
using Marten;

namespace Core.Marten;

public class MessageContextSessionFactory(IDocumentStore store): ISessionFactory
{
    public IQuerySession QuerySession() => store.QuerySession();

    public IDocumentSession OpenSession()
    {
        var session = store.LightweightSession();
        var values = MessageContext.Inherit();

        session.CorrelationId = values.CorrelationId;
        session.CausationId = values.CausationId;
        if (values.CustomerId != null)
            session.SetHeader(MessageContext.CustomerId, values.CustomerId);

        return session;
    }
}
