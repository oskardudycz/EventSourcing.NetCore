using Core.Messaging;
using Payments.Messaging;

namespace Payments.Authorization;

public class PaymentTimeoutWorker(PendingPayments pendingPayments, IMessageBus messageBus)
{
    public async Task Handle(DateTimeOffset now, CancellationToken ct)
    {
        foreach (var paymentId in await pendingPayments.TimedOutAt(now, ct))
        {
            using var flow = MessageContext.NewFlow("time out payment");
            await messageBus.Publish([new TimeOutPayment(paymentId.Value, now)], ct);
        }
    }
}
