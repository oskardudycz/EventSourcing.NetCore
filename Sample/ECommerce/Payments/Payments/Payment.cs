using Payments.Messaging;
using static Payments.Messaging.PaymentEvent;

namespace Payments;

public record Payment(
    string? PaymentId,
    string? ReferenceId,
    double Amount,
    PaymentStatus? Status,
    DateTimeOffset? TimesOutAt,
    DateTimeOffset? CaptureBefore,
    CheckoutSession? CheckoutSession
)
{
    public static Payment Initial() => new(null, null, 0, null, null, null, null);

    public bool Exists => Status != null;

    public bool IsPending => Status == PaymentStatus.Pending;

    public CheckoutSession? OpenCheckoutSession(DateTimeOffset now) =>
        CheckoutSession != null && now < CheckoutSession.ExpiresAt ? CheckoutSession : null;

    public static Payment Evolve(Payment state, PaymentEvent @event) =>
        @event switch
        {
            PaymentAuthorizationRequested requested =>
                state with
                {
                    PaymentId = requested.PaymentId,
                    ReferenceId = requested.ReferenceId,
                    Amount = requested.Amount,
                    Status = PaymentStatus.Pending,
                    TimesOutAt = requested.TimesOutAt
                },
            CheckoutSessionCreated created =>
                state with { CheckoutSession = new CheckoutSession(created.Url, created.ExpiresAt) },
            PaymentEvent.PaymentAuthorized authorized =>
                state with { Status = PaymentStatus.Authorized, CaptureBefore = authorized.CaptureBefore },
            PaymentCaptureRequested => state with { Status = PaymentStatus.CaptureRequested },
            PaymentEvent.PaymentCaptured => state with { Status = PaymentStatus.Captured },
            PaymentCaptureFailed => state with { Status = PaymentStatus.Failed },
            PaymentCanceled => state with { Status = PaymentStatus.Canceled },
            PaymentTimedOut => state with { Status = PaymentStatus.Failed },
            PaymentAuthorizationExpired => state with { Status = PaymentStatus.Failed },
            _ => state
        };
}

public enum PaymentStatus
{
    Pending,
    Authorized,
    CaptureRequested,
    Captured,
    Canceled,
    Failed
}

public record PaymentValidity(TimeSpan ValidityTime)
{
    public DateTimeOffset TimesOutAt(DateTimeOffset requestedAt) => requestedAt + ValidityTime;
}
