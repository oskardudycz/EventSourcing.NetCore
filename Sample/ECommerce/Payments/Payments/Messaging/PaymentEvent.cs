namespace Payments.Messaging;

public static class PaymentEvent
{
    public record PaymentAuthorizationRequested(
        string PaymentId,
        string ReferenceId,
        double Amount,
        DateTimeOffset RequestedAt,
        DateTimeOffset TimesOutAt
    );

    public record PaymentAuthorized(
        string PaymentId,
        DateTimeOffset AuthorizedAt,
        DateTimeOffset CaptureBefore
    );

    public record PaymentCaptureRequested(
        string PaymentId,
        double Amount,
        DateTimeOffset RequestedAt
    );

    public record PaymentCaptured(
        string PaymentId,
        double Amount,
        DateTimeOffset CapturedAt
    );

    public record PaymentCaptureFailed(
        string PaymentId,
        CaptureFailureReason Reason,
        DateTimeOffset FailedAt
    );

    public record PaymentCanceled(
        string PaymentId,
        DateTimeOffset CanceledAt
    );

    public record PaymentTimedOut(
        string PaymentId,
        DateTimeOffset TimedOutAt
    );

    public record PaymentAuthorizationExpired(
        string PaymentId,
        DateTimeOffset ExpiredAt
    );
}
