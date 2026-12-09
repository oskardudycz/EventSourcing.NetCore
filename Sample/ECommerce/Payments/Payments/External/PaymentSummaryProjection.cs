using Marten.Events.Aggregation;
using static Payments.Messaging.PaymentEvent;

namespace Payments.External;

public class PaymentSummaryProjection: SingleStreamProjection<PaymentSummary, string>
{
    public PaymentSummary Create(PaymentAuthorizationRequested requested) =>
        new(requested.PaymentId, requested.ReferenceId);
}
