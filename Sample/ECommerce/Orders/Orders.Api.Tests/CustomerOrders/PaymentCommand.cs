namespace Orders.Api.Tests.CustomerOrders;

public record ConfirmPaymentAuthorization(
    string PaymentId,
    DateTimeOffset CaptureBefore,
    DateTimeOffset? Now
);
