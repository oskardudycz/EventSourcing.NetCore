using Marten;
using Payments.Messaging;

namespace Payments.External;

public class PaymentSummaries(IDocumentStore store)
{
    public async Task<PaymentSummary?> Get(PaymentId paymentId, CancellationToken ct)
    {
        await using var session = store.QuerySession();

        return await session.LoadAsync<PaymentSummary>(paymentId.Value, ct);
    }
}
