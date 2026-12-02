namespace Orders.Messaging;

public record AuthorizePayment(
    string PaymentId,
    string ReferenceId,
    double Amount,
    DateTimeOffset? Now,
    DateTimeOffset? TimesOutAt
);

public record CapturePayment(
    string PaymentId,
    DateTimeOffset? Now
);

public record CancelPayment(
    string PaymentId,
    DateTimeOffset? Now
);
