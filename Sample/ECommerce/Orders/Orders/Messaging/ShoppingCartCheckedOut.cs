namespace Orders.Messaging;

public record ShoppingCartCheckedOut(
    string CartId,
    Guid CustomerId,
    ShoppingCartCheckedOut.PricedProductItem[] ProductItems,
    double TotalPrice,
    DateTimeOffset CheckedOutAt
)
{
    public record ProductItem(
        Guid ProductId,
        int Quantity
    );

    public record PricedProductItem(
        ProductItem ProductItem,
        double UnitPrice
    );
}
