using Carts.Messaging;

namespace Carts.Products;

public record ProductItems(IReadOnlyList<PricedProductItem> Items)
{
    public ProductItems Add(PricedProductItem productItem)
    {
        var clone = Items.ToList();

        var currentProductItem = Find(productItem);

        if (currentProductItem == null)
            clone.Add(productItem);
        else
            clone[clone.IndexOf(currentProductItem)] = currentProductItem.MergeWith(productItem);

        return new ProductItems(clone);
    }

    public ProductItems Remove(PricedProductItem productItem)
    {
        var clone = Items.ToList();

        var currentProductItem = AssertThatCanRemove(productItem);

        if (currentProductItem.Quantity == productItem.Quantity)
            clone.Remove(currentProductItem);
        else
            clone[clone.IndexOf(currentProductItem)] = currentProductItem.Subtract(productItem);

        return new ProductItems(clone);
    }

    public ProductItems ChangeUnitPrice(Guid productId, double unitPrice)
    {
        var clone = Items.ToList();

        var current = Find(productId);

        if (current != null)
            clone[clone.IndexOf(current)] = new PricedProductItem(current.ProductItem, unitPrice);

        return new ProductItems(clone);
    }

    public PricedProductItem? Find(Guid productId) =>
        Items.FirstOrDefault(pi => pi.ProductId == productId);

    private PricedProductItem? Find(PricedProductItem productItem) =>
        Items.FirstOrDefault(pi => pi.MatchesProductAndUnitPrice(productItem));

    public PricedProductItem AssertThatCanRemove(PricedProductItem productItem)
    {
        var currentProductItem = Find(productItem) ?? throw new InvalidOperationException("Product item wasn't found");

        if (currentProductItem.Quantity < productItem.Quantity)
            throw new InvalidOperationException("Not enough product items");

        return currentProductItem;
    }

    public double TotalPrice() =>
        Math.Round(Items.Sum(pi => pi.TotalPrice) * 100) / 100.0;

    public static ProductItems Empty() => new([]);
}
