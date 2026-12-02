using ECommerce.ShoppingCarts.ProductItems;

namespace ECommerce.Pricing.ProductPricing;

public interface IProductPriceCalculator
{
    public PricedProductItem Calculate(ProductItem productItem);
}
