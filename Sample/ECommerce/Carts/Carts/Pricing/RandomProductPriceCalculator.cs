using System.Collections.Concurrent;
using Carts.Messaging;

namespace Carts.Pricing;

public class RandomProductPriceCalculator: IProductPriceCalculator
{
    private readonly ConcurrentDictionary<Guid, double> productPrices = new();

    public PricedProductItem Calculate(ProductItem productItem)
    {
        var price = productPrices.GetOrAdd(productItem.ProductId, _ => (1 + Random.Shared.Next(9999)) / 100.0);

        return new PricedProductItem(productItem, price);
    }
}
