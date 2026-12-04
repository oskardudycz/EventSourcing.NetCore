using Carts.Messaging;
using Carts.Products;
using Shouldly;
using Xunit;

namespace Carts.Tests.Products;

public class ProductItemsTests
{
    private readonly Guid shoes = Guid.NewGuid();
    private readonly Guid shirt = Guid.NewGuid();

    private static PricedProductItem PricedProductItem(Guid productId, int quantity, double unitPrice) =>
        new(new ProductItem(productId, quantity), unitPrice);

    [Fact]
    public void TheTotalPriceIsInWholeCents()
    {
        var productItems =
            ProductItems.Empty().Add(PricedProductItem(shoes, 1, 92.78)).Add(PricedProductItem(shirt, 3, 0.1));

        productItems.TotalPrice().ShouldBe(93.08);
    }

    [Fact]
    public void ALineTotalIsInWholeCents() =>
        PricedProductItem(shirt, 3, 0.1).TotalPrice.ShouldBe(0.3);

    [Fact]
    public void AddingTheSameProductTwiceSumsTheQuantities()
    {
        var productItems =
            ProductItems.Empty().Add(PricedProductItem(shoes, 2, 10)).Add(PricedProductItem(shoes, 3, 10));

        productItems.Items.ShouldBe([PricedProductItem(shoes, 5, 10)]);
    }

    [Fact]
    public void AddingADifferentProductKeepsBothLines()
    {
        var productItems =
            ProductItems.Empty().Add(PricedProductItem(shoes, 2, 10)).Add(PricedProductItem(shirt, 3, 5));

        productItems.Items.ShouldBe([PricedProductItem(shoes, 2, 10), PricedProductItem(shirt, 3, 5)]);
    }

    [Fact]
    public void AddingTheSameProductAtADifferentUnitPriceKeepsBothLines()
    {
        var productItems =
            ProductItems.Empty().Add(PricedProductItem(shoes, 2, 10)).Add(PricedProductItem(shoes, 3, 12));

        productItems.Items.ShouldBe([PricedProductItem(shoes, 2, 10), PricedProductItem(shoes, 3, 12)]);
    }

    [Fact]
    public void RemovingPartOfTheQuantityLeavesTheRest()
    {
        var productItems =
            ProductItems.Empty().Add(PricedProductItem(shoes, 5, 10)).Remove(PricedProductItem(shoes, 2, 10));

        productItems.Items.ShouldBe([PricedProductItem(shoes, 3, 10)]);
    }

    [Fact]
    public void RemovingTheWholeQuantityDropsTheLine()
    {
        var productItems =
            ProductItems.Empty().Add(PricedProductItem(shoes, 5, 10)).Remove(PricedProductItem(shoes, 5, 10));

        productItems.Items.ShouldBeEmpty();
    }

    [Fact]
    public void ChangingTheUnitPriceOfAProductChangesOnlyItsLine()
    {
        var productItems = ProductItems.Empty()
            .Add(PricedProductItem(shoes, 2, 10))
            .Add(PricedProductItem(shirt, 3, 5))
            .ChangeUnitPrice(shoes, 12);

        productItems.Items.ShouldBe([PricedProductItem(shoes, 2, 12), PricedProductItem(shirt, 3, 5)]);
    }

    [Fact]
    public void FindingAProductGivesItsLine()
    {
        var productItems = ProductItems.Empty().Add(PricedProductItem(shoes, 2, 10));

        productItems.Find(shoes).ShouldBe(PricedProductItem(shoes, 2, 10));
        productItems.Find(shirt).ShouldBeNull();
    }

    [Fact]
    public void RemovingMoreThanWasAddedThrows()
    {
        var productItems = ProductItems.Empty().Add(PricedProductItem(shoes, 2, 10));

        Should.Throw<InvalidOperationException>(() => productItems.Remove(PricedProductItem(shoes, 3, 10)))
            .Message.ShouldBe("Not enough product items");
    }

    [Fact]
    public void RemovingAProductThatWasNeverAddedThrows()
    {
        var productItems = ProductItems.Empty().Add(PricedProductItem(shoes, 2, 10));

        Should.Throw<InvalidOperationException>(() => productItems.Remove(PricedProductItem(shirt, 1, 5)))
            .Message.ShouldBe("Product item wasn't found");
    }
}
