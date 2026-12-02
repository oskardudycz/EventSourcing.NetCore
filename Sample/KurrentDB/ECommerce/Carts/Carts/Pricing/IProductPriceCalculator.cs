using Carts.ShoppingCarts.Products;

namespace Carts.Pricing;

public interface IProductPriceCalculator
{
    public IReadOnlyList<PricedProductItem> Calculate(params ProductItem[] productItems);
}
