namespace Orders.Products;

public record PricedProductItem(Guid ProductId, int Quantity, decimal UnitPrice)
{
    public static PricedProductItem Create(Guid? productId, int? quantity, decimal? unitPrice) =>
        new(
            productId ?? throw new ArgumentNullException(nameof(productId)),
            quantity ?? throw new ArgumentNullException(nameof(quantity)),
            unitPrice ?? throw new ArgumentNullException(nameof(unitPrice))
        );
}
