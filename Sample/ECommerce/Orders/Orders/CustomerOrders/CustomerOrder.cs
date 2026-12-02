namespace Orders.CustomerOrders;

public record CustomerOrder(
    string OrderId,
    Guid CustomerId,
    DateTimeOffset PlacedAt,
    double TotalPrice,
    Progress Progress,
    long Version
);
