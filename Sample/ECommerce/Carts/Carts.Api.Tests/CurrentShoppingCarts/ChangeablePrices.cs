using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.CurrentShoppingCarts;

public class ChangeablePrices
{
    public const double DefaultUnitPrice = 100;

    private readonly Dictionary<Guid, double> prices = [];

    public TestStep PriceOf(Guid productId, double unitPrice) =>
        Action(_ =>
        {
            prices[productId] = unitPrice;
            return Task.CompletedTask;
        });
}
