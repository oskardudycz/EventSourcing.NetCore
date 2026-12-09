namespace Payments.Authorization;

public record PendingPayment(string PaymentId, DateTimeOffset TimesOutAt);
