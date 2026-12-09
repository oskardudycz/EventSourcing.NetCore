using System.Text.Json.Serialization;

namespace Payments.Messaging;

public record AuthorizePayment(
    string PaymentId,
    string ReferenceId,
    double Amount,
    DateTimeOffset? Now,
    DateTimeOffset? TimesOutAt
);

public record ConfirmPaymentAuthorization(
    string PaymentId,
    DateTimeOffset CaptureBefore,
    DateTimeOffset? Now
);

public record CapturePayment(
    string PaymentId,
    DateTimeOffset? Now
);

public record ConfirmPaymentCapture(
    string PaymentId,
    DateTimeOffset? Now
);

public record RecordCheckoutSession(
    string PaymentId,
    CheckoutSession Session,
    DateTimeOffset? Now
);

public record FailPaymentCapture(
    string PaymentId,
    CaptureFailureReason Reason,
    DateTimeOffset? Now
);

[JsonConverter(typeof(JsonStringEnumConverter<CaptureFailureReason>))]
public enum CaptureFailureReason
{
    UnexpectedError
}

public record CancelPayment(
    string PaymentId,
    DateTimeOffset? Now
);

public record TimeOutPayment(
    string PaymentId,
    DateTimeOffset TimedOutAt
);

public record ExpirePaymentAuthorization(
    string PaymentId,
    DateTimeOffset ExpiredAt
);
