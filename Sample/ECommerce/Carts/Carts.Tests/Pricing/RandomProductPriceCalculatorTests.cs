using Carts.Messaging;
using Carts.Pricing;
using Shouldly;
using Xunit;

namespace Carts.Tests.Pricing;

public class RandomProductPriceCalculatorTests
{
    private readonly RandomProductPriceCalculator prices = new();

    [Fact]
    public void PricingTheSameProductAgainGivesTheSameUnitPrice()
    {
        var productId = Guid.NewGuid();

        var first = prices.Calculate(new ProductItem(productId, 1));
        var second = prices.Calculate(new ProductItem(productId, 3));

        second.UnitPrice.ShouldBe(first.UnitPrice);
    }

    [Fact]
    public void UnitPricesAreInWholeCents()
    {
        for (var i = 0; i < 1000; i++)
        {
            var unitPrice = prices.Calculate(new ProductItem(Guid.NewGuid(), 1)).UnitPrice;

            ((decimal)unitPrice).Scale.ShouldBeLessThanOrEqualTo((byte)2);
        }
    }

    [Fact]
    public async Task ConcurrentRequestsForOneNewProductGetOnePrice()
    {
        const int threads = 50;

        for (var round = 0; round < 20; round++)
        {
            var productItem = new ProductItem(Guid.NewGuid(), 1);
            var start = new TaskCompletionSource();
            var results = Enumerable.Range(0, threads)
                .Select(_ => Task.Run(async () =>
                {
                    await start.Task;
                    return prices.Calculate(productItem).UnitPrice;
                }))
                .ToArray();

            start.SetResult();

            var unitPrices = await Task.WhenAll(results);
            unitPrices.ShouldAllBe(unitPrice => unitPrice == unitPrices[0]);
        }
    }
}
