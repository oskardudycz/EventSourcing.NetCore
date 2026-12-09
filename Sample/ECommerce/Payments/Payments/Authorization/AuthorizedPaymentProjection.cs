using Marten.Events.Aggregation;
using static Payments.Messaging.PaymentEvent;

namespace Payments.Authorization;

public class AuthorizedPaymentProjection: SingleStreamProjection<AuthorizedPayment, string>
{
    public AuthorizedPayment Create(PaymentAuthorized authorized) =>
        new(authorized.PaymentId, authorized.CaptureBefore);

    public bool ShouldDelete(PaymentCaptureRequested _) => true;

    public bool ShouldDelete(PaymentCanceled _) => true;

    public bool ShouldDelete(PaymentAuthorizationExpired _) => true;
}
