using Core.Projections;

namespace Orders.CustomerOrders;

public record OrderStatus(
    string OrderId,
    Guid CustomerId,
    PricedProductItem[] ProductItems,
    double TotalPrice,
    DateTimeOffset PlacedAt,
    string PaymentId,
    string? Carrier,
    string? TrackingNumber,
    Progress Progress,
    long Version,
    IReadOnlyList<OrderAction> Actions
): IVersioned;
