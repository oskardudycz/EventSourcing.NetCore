using Orders.CustomerOrders;

namespace Orders.Messaging;

public static class OrderEvent
{
    public record OrderPlaced(
        string OrderId,
        string CartId,
        Guid CustomerId,
        PricedProductItem[] ProductItems,
        double TotalPrice,
        DateTimeOffset PlacedAt
    );
}
