using Carts.Messaging;

namespace Carts.Pricing;

public interface IProductPriceCalculator
{
    PricedProductItem Calculate(ProductItem productItem);
}
