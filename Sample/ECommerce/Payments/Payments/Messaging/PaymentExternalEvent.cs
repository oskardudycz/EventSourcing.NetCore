namespace Payments.Messaging;

public interface IPaymentExternalEvent;

public record PaymentAuthorized(
    string ReferenceId,
    string PaymentId,
    DateTimeOffset AuthorizedAt
): IPaymentExternalEvent;

public record PaymentCaptured(
    string ReferenceId,
    string PaymentId,
    DateTimeOffset CapturedAt
): IPaymentExternalEvent;

public record PaymentFailed(
    string ReferenceId,
    string PaymentId,
    DateTimeOffset FailedAt
): IPaymentExternalEvent;
