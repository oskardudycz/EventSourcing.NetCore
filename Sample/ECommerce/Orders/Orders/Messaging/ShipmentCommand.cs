namespace Orders.Messaging;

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

public record ReleaseStock(
    string ShipmentId,
    DateTimeOffset? Now
);
