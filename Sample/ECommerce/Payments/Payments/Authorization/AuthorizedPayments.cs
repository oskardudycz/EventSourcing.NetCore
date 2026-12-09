using Marten;
using Payments.Messaging;

namespace Payments.Authorization;

public class AuthorizedPayments(IDocumentStore store)
{
    public async Task<IReadOnlyList<PaymentId>> ExpiredAt(DateTimeOffset now, CancellationToken ct)
    {
        await using var session = store.QuerySession();

        var expired = await session.Query<AuthorizedPayment>()
            .Where(payment => payment.CaptureBefore <= now)
            .ToListAsync(ct);

        return expired.Select(payment => new PaymentId(payment.PaymentId)).ToList();
    }
}
