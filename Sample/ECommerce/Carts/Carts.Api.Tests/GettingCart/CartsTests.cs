using Carts.CurrentShoppingCarts;
using Carts.Messaging;
using Shouldly;
using Xunit;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.Api.Tests.GettingCart;

[Collection(ShoppingCartsHostCollection.Name)]
public class CartsTests
{
    private readonly ShoppingCartsHost host;
    private readonly Guid customerId = Guid.NewGuid();
    private readonly string cartId;
    private readonly Guid shoes = Guid.NewGuid();
    private readonly Guid shirt = Guid.NewGuid();
    private readonly DateTimeOffset now = DateTimeOffset.Now;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    public CartsTests(ShoppingCartsHost host)
    {
        this.host = host;
        cartId = ShoppingCartId.Of(customerId, 1).Value;
    }

    [Fact]
    public async Task TheFirstProductStartsTheCartWithItsPriceAndTotal()
    {
        await host.Append(cartId, Added(shoes, 2, 50), ct);

        var cart = await Get();

        cart.CustomerId.ShouldBe(customerId);
        cart.Lines.ShouldBe([new Cart.Line(shoes, 2, 50)]);
        cart.TotalPrice.ShouldBe(100);
        cart.CheckedOut.ShouldBeFalse();
        cart.Version.ShouldBe(0);
    }

    [Fact]
    public async Task AddingTheSameProductAgainAddsToItsLine()
    {
        await host.Append(cartId, Added(shoes, 2, 50), ct);
        await host.Append(cartId, Added(shirt, 1, 30), ct);
        await host.Append(cartId, Added(shoes, 1, 50), ct);

        var cart = await Get();

        cart.Lines.ShouldBe([new Cart.Line(shoes, 3, 50), new Cart.Line(shirt, 1, 30)]);
        cart.TotalPrice.ShouldBe(180);
        cart.Version.ShouldBe(2);
    }

    [Fact]
    public async Task RemovingAProductLowersItsQuantityAndRemovingTheRestDropsTheLine()
    {
        await host.Append(cartId, Added(shoes, 2, 50), ct);
        await host.Append(cartId, Removed(shoes, 1, 50), ct);

        (await Get()).Lines.ShouldBe([new Cart.Line(shoes, 1, 50)]);

        await host.Append(cartId, Removed(shoes, 1, 50), ct);

        (await Get()).Lines.ShouldBeEmpty();
        (await Get()).TotalPrice.ShouldBe(0);
    }

    [Fact]
    public async Task AChangedPriceShowsTheNewPriceAndTotal()
    {
        await host.Append(cartId, Added(shoes, 2, 50), ct);
        await host.Append(cartId, new ProductItemPriceChanged(cartId, shoes, 50, 60, now), ct);

        var cart = await Get();

        cart.Lines.ShouldBe([new Cart.Line(shoes, 2, 60)]);
        cart.TotalPrice.ShouldBe(120);
    }

    [Fact]
    public async Task CheckingOutMarksTheCartCheckedOut()
    {
        await host.Append(cartId, Added(shoes, 2, 50), ct);
        await host.Append(cartId, new ShoppingCartEvent.ShoppingCartCheckedOut(cartId, now), ct);

        (await Get()).CheckedOut.ShouldBeTrue();
    }

    private async Task<Cart> Get() =>
        (await host.Load<Cart>(cartId, ct)).ShouldNotBeNull();

    private ProductItemAddedToShoppingCart Added(Guid productId, int quantity, double unitPrice) =>
        new(cartId, customerId, new PricedProductItem(new ProductItem(productId, quantity), unitPrice), now);

    private ProductItemRemovedFromShoppingCart Removed(Guid productId, int quantity, double unitPrice) =>
        new(cartId, new PricedProductItem(new ProductItem(productId, quantity), unitPrice), now);
}
