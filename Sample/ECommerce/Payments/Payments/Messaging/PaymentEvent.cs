namespace Payments.Messaging;

public abstract record PaymentEvent
{
    public record PaymentAuthorizationRequested(
        string PaymentId,
        string ReferenceId,
        double Amount,
        DateTimeOffset RequestedAt,
        DateTimeOffset TimesOutAt
    ): PaymentEvent;

    public record CheckoutSessionCreated(
        string PaymentId,
        Uri Url,
        DateTimeOffset ExpiresAt
    ): PaymentEvent;

    public record PaymentAuthorized(
        string PaymentId,
        DateTimeOffset AuthorizedAt,
        DateTimeOffset CaptureBefore
    ): PaymentEvent;

    public record PaymentCaptureRequested(
        string PaymentId,
        double Amount,
        DateTimeOffset RequestedAt
    ): PaymentEvent;

    public record PaymentCaptured(
        string PaymentId,
        double Amount,
        DateTimeOffset CapturedAt
    ): PaymentEvent;

    public record PaymentCaptureFailed(
        string PaymentId,
        CaptureFailureReason Reason,
        DateTimeOffset FailedAt
    ): PaymentEvent;

    public record PaymentCanceled(
        string PaymentId,
        DateTimeOffset CanceledAt
    ): PaymentEvent;

    public record PaymentTimedOut(
        string PaymentId,
        DateTimeOffset TimedOutAt
    ): PaymentEvent;

    public record PaymentAuthorizationExpired(
        string PaymentId,
        DateTimeOffset ExpiredAt
    ): PaymentEvent;
}
