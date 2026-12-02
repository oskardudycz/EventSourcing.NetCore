using ECommerce.Domain.ShoppingCarts.Products;

namespace ECommerce.Domain.Pricing;

public interface IProductPriceCalculator
{
    public IReadOnlyList<PricedProductItem> Calculate(params ProductItem[] productItems);
}
