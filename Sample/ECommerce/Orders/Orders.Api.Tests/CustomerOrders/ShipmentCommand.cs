namespace Orders.Api.Tests.CustomerOrders;

public record ConfirmPackageSent(
    string ShipmentId,
    string Carrier,
    string TrackingNumber,
    DateTimeOffset? Now
);
