namespace Shipments.Messaging;

public record ProductItem(
    Guid ProductId,
    int Quantity
);

public record ReserveStock(
    string ReferenceId,
    ProductItem[] ProductItems,
    bool? ProductsAvailable,
    DateTimeOffset? Now
);

public record RequestFulfillment(
    string ShipmentId,
    DateTimeOffset? Now
);

public record ConfirmPackageSent(
    string ShipmentId,
    string Carrier,
    string TrackingNumber,
    DateTimeOffset? Now
);

public record RejectFulfillment(
    string ShipmentId,
    DateTimeOffset? Now
);

public record DeliverPackage(
    string ShipmentId,
    DateTimeOffset? Now
);

public record ReleaseStock(
    string ShipmentId,
    DateTimeOffset? Now
);
