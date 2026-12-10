using Core.Messaging;
using Payments.Messaging;

namespace Payments.Authorization;

public class AuthorizationExpiryWorker(AuthorizedPayments authorizedPayments, IMessageBus messageBus)
{
    public async Task Handle(DateTimeOffset now, CancellationToken ct)
    {
        foreach (var paymentId in await authorizedPayments.ExpiredAt(now, ct))
        {
            using var flow = MessageContext.NewFlow("expire payment authorization");
            await messageBus.Publish([new ExpirePaymentAuthorization(paymentId.Value, now)], ct);
        }
    }
}
