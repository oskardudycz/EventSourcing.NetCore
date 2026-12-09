using Marten;
using Payments.Messaging;

namespace Payments.Authorization;

public class PendingPayments(IDocumentStore store)
{
    public async Task<IReadOnlyList<PaymentId>> TimedOutAt(DateTimeOffset now, CancellationToken ct)
    {
        await using var session = store.QuerySession();

        var timedOut = await session.Query<PendingPayment>()
            .Where(payment => payment.TimesOutAt <= now)
            .ToListAsync(ct);

        return timedOut.Select(payment => new PaymentId(payment.PaymentId)).ToList();
    }
}
