using Marten.Events.Aggregation;
using static Payments.Messaging.PaymentEvent;

namespace Payments.Authorization;

public class PendingPaymentProjection: SingleStreamProjection<PendingPayment, string>
{
    public PendingPayment Create(PaymentAuthorizationRequested requested) =>
        new(requested.PaymentId, requested.TimesOutAt);

    public bool ShouldDelete(PaymentAuthorized _) => true;

    public bool ShouldDelete(PaymentTimedOut _) => true;
}
