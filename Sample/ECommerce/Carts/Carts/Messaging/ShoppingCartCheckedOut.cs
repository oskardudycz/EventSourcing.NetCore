using System.Text.Json.Serialization;

namespace Carts.Messaging;

public record ProductItem(
    Guid ProductId,
    int Quantity
)
{
    public Guid ProductId { get; } =
        ProductId != Guid.Empty ? ProductId : throw new ArgumentException("Product id is required");

    public int Quantity { get; } =
        Quantity > 0 ? Quantity : throw new ArgumentException("Quantity has to be a positive number");
}

public record PricedProductItem(
    ProductItem ProductItem,
    double UnitPrice
)
{
    public double UnitPrice { get; } =
        UnitPrice > 0 ? UnitPrice : throw new ArgumentException("Unit Price has to be a positive number");

    [JsonIgnore]
    public Guid ProductId => ProductItem.ProductId;

    [JsonIgnore]
    public int Quantity => ProductItem.Quantity;

    [JsonIgnore]
    public double TotalPrice => Math.Round(Quantity * UnitPrice * 100) / 100.0;

    internal bool MatchesProductAndUnitPrice(PricedProductItem pricedProductItem) =>
        ProductId == pricedProductItem.ProductId && UnitPrice == pricedProductItem.UnitPrice;

    internal PricedProductItem MergeWith(PricedProductItem productItem)
    {
        if (ProductId != productItem.ProductId)
            throw new ArgumentException("Product ids do not match.");
        if (UnitPrice != productItem.UnitPrice)
            throw new ArgumentException("Product unit prices do not match.");

        return new PricedProductItem(new ProductItem(ProductId, Quantity + productItem.Quantity), UnitPrice);
    }

    internal PricedProductItem Subtract(PricedProductItem productItem)
    {
        if (ProductId != productItem.ProductId)
            throw new ArgumentException("Product ids do not match.");
        if (UnitPrice != productItem.UnitPrice)
            throw new ArgumentException("Product unit prices do not match.");

        return new PricedProductItem(new ProductItem(ProductId, Quantity - productItem.Quantity), UnitPrice);
    }
}

public record ShoppingCartCheckedOut(
    string CartId,
    Guid CustomerId,
    PricedProductItem[] ProductItems,
    double TotalPrice,
    DateTimeOffset CheckedOutAt
);
