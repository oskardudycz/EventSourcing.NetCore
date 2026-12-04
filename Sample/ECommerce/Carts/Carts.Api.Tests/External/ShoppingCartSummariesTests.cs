using Carts.External;
using Carts.Messaging;
using Shouldly;
using Xunit;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.Api.Tests.External;

[Collection(ShoppingCartsHostCollection.Name)]
public class ShoppingCartSummariesTests
{
    private const double UnitPrice = 12.5;

    private readonly ShoppingCartSummaries summaries;
    private readonly Guid customerId = Guid.NewGuid();
    private readonly string shoppingCartId;
    private readonly ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly ProductItem shirt = new(Guid.NewGuid(), 3);
    private readonly PricedProductItem pricedShoes;
    private readonly PricedProductItem pricedShirt;
    private readonly DateTimeOffset now = DateTimeOffset.Now;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private long nextPosition;

    public ShoppingCartSummariesTests(ShoppingCartsHost host)
    {
        summaries = host.Service<ShoppingCartSummaries>();
        shoppingCartId = ShoppingCartId.Of(customerId, 1).Value;
        pricedShoes = new PricedProductItem(shoes, UnitPrice);
        pricedShirt = new PricedProductItem(shirt, UnitPrice);
    }

    [Fact]
    public async Task TheFirstProductStoresTheSummaryOfTheCustomer()
    {
        await Publish(Added(pricedShoes));

        var summary = await Summary();

        summary.CustomerId.ShouldBe(customerId);
        summary.ProductItems.ShouldBe([pricedShoes]);
        summary.TotalPrice.ShouldBe(25);
    }

    [Fact]
    public async Task AddingProductItemsSumsTheirPrices()
    {
        await Publish(Added(pricedShoes), Added(pricedShirt));

        var summary = await Summary();

        summary.ProductItems.ShouldBe([pricedShoes, pricedShirt]);
        summary.TotalPrice.ShouldBe(62.5);
    }

    [Fact]
    public async Task AddingTheSameProductTwiceMergesQuantities()
    {
        await Publish(Added(pricedShoes), Added(pricedShoes));

        var summary = await Summary();

        summary.ProductItems.ShouldBe([new PricedProductItem(new ProductItem(shoes.ProductId, 4), UnitPrice)]);
        summary.TotalPrice.ShouldBe(50);
    }

    [Fact]
    public async Task RemovingProductItemSubtractsItsPrice()
    {
        await Publish(
            Added(pricedShoes),
            Added(pricedShirt),
            new ProductItemRemovedFromShoppingCart(shoppingCartId, pricedShoes, now)
        );

        var summary = await Summary();

        summary.ProductItems.ShouldBe([pricedShirt]);
        summary.TotalPrice.ShouldBe(37.5);
    }

    [Fact]
    public async Task APriceChangeUpdatesTheLineAndTheTotal()
    {
        await Publish(
            Added(pricedShoes),
            Added(pricedShirt),
            new ProductItemPriceChanged(shoppingCartId, shoes.ProductId, UnitPrice, 15, now)
        );

        var summary = await Summary();

        summary.ProductItems.ShouldBe([new PricedProductItem(shoes, 15), pricedShirt]);
        summary.TotalPrice.ShouldBe(67.5);
    }

    [Fact]
    public async Task CheckingOutKeepsTheSummaryAndReachesItsPosition()
    {
        await Publish(Added(pricedShoes), new ShoppingCartEvent.ShoppingCartCheckedOut(shoppingCartId, now));

        var summary = await Summary();

        summary.CustomerId.ShouldBe(customerId);
        summary.ProductItems.ShouldBe([pricedShoes]);
        summary.TotalPrice.ShouldBe(25);
        summary.Version.ShouldBe(1);
    }

    [Fact]
    public async Task RedeliveredEventIsAppliedOnlyOnce()
    {
        await Publish(Added(pricedShoes));

        await RepublishAt(0, Added(pricedShoes));

        var summary = await Summary();

        summary.ProductItems.ShouldBe([pricedShoes]);
        summary.TotalPrice.ShouldBe(25);
    }

    private ProductItemAddedToShoppingCart Added(PricedProductItem productItem) =>
        new(shoppingCartId, customerId, productItem, now);

    private async Task Publish(params ShoppingCartEvent[] events)
    {
        foreach (var @event in events)
            await RepublishAt(nextPosition++, @event);
    }

    private Task RepublishAt(long position, ShoppingCartEvent @event) =>
        summaries.Handle(@event, position, ct);

    private async Task<ShoppingCartSummary> Summary() =>
        (await summaries.Get(shoppingCartId, ct)).ShouldNotBeNull();
}
