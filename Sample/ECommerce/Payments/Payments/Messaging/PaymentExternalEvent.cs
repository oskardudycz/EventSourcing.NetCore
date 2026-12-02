namespace Payments.Messaging;

public record PaymentAuthorized(
    string ReferenceId,
    string PaymentId,
    DateTimeOffset AuthorizedAt
);

public record PaymentCaptured(
    string ReferenceId,
    string PaymentId,
    DateTimeOffset CapturedAt
);

public record PaymentFailed(
    string ReferenceId,
    string PaymentId,
    DateTimeOffset FailedAt
);
