namespace Orders.CustomerOrders;

public record PricedProductItem(
    Guid ProductId,
    int Quantity,
    double UnitPrice
);
