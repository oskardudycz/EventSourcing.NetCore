using System.Collections.Concurrent;
using Carts.Messaging;
using Carts.Pricing;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.CurrentShoppingCarts;

public class ChangeablePrices: IProductPriceCalculator
{
    public const double DefaultUnitPrice = 100;

    private static readonly ConcurrentDictionary<Guid, double> Prices = [];

    public TestStep PriceOf(Guid productId, double unitPrice) =>
        Action(_ =>
        {
            Prices[productId] = unitPrice;
            return Task.CompletedTask;
        });

    public PricedProductItem Calculate(ProductItem productItem) =>
        new(productItem, Prices.GetValueOrDefault(productItem.ProductId, DefaultUnitPrice));
}
