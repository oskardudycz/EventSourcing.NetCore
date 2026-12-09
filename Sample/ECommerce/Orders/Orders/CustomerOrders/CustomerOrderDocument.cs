namespace Orders.CustomerOrders;

public record CustomerOrderDocument(
    string Id,
    string OrderId,
    Guid CustomerId,
    DateTimeOffset PlacedAt,
    double TotalPrice,
    Progress Progress,
    bool Shipped,
    long Version
)
{
    public CustomerOrder ToResponse() => new(OrderId, CustomerId, PlacedAt, TotalPrice, Progress, Version);
}
