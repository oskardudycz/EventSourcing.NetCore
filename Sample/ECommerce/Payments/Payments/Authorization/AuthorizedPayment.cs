namespace Payments.Authorization;

public record AuthorizedPayment(string PaymentId, DateTimeOffset CaptureBefore);
