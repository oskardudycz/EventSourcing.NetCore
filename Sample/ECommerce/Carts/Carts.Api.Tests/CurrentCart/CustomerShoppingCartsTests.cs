using Carts.CurrentCart;
using Carts.Messaging;
using Shouldly;
using Xunit;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.Api.Tests.CurrentCart;

[Collection(ShoppingCartsHostCollection.Name)]
public class CustomerShoppingCartsTests
{
    private readonly ShoppingCartsHost host;
    private readonly CustomerShoppingCarts customerShoppingCarts;
    private readonly Guid customerId = Guid.NewGuid();
    private readonly string firstCartId;
    private readonly string secondCartId;
    private readonly PricedProductItem shoes = new(new ProductItem(Guid.NewGuid(), 1), 10);
    private readonly DateTimeOffset now = DateTimeOffset.Now;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    public CustomerShoppingCartsTests(ShoppingCartsHost host)
    {
        this.host = host;
        customerShoppingCarts = host.Service<CustomerShoppingCarts>();
        firstCartId = ShoppingCartId.Of(customerId, 1).Value;
        secondCartId = ShoppingCartId.Of(customerId, 2).Value;
    }

    [Fact]
    public async Task ACustomerWithNoCartHasNoCurrentCartAndZeroCarts()
    {
        (await customerShoppingCarts.CurrentOf(customerId, ct)).ShouldBeNull();
        (await customerShoppingCarts.CountOf(customerId, ct)).ShouldBe(0);
    }

    [Fact]
    public async Task TheFirstProductMakesItsCartTheCurrentOne()
    {
        await host.Append(firstCartId, new ProductItemAddedToShoppingCart(firstCartId, customerId, shoes, now), ct);

        (await customerShoppingCarts.CurrentOf(customerId, ct)).ShouldBe(firstCartId);
        (await customerShoppingCarts.CountOf(customerId, ct)).ShouldBe(1);
    }

    [Fact]
    public async Task ACheckedOutCartIsNoLongerCurrentButStillCounts()
    {
        await host.Append(firstCartId, new ProductItemAddedToShoppingCart(firstCartId, customerId, shoes, now), ct);
        await host.Append(firstCartId, new ShoppingCartEvent.ShoppingCartCheckedOut(firstCartId, now), ct);

        (await customerShoppingCarts.CurrentOf(customerId, ct)).ShouldBeNull();
        (await customerShoppingCarts.CountOf(customerId, ct)).ShouldBe(1);
    }

    [Fact]
    public async Task TheNextCartBecomesCurrent()
    {
        await host.Append(firstCartId, new ProductItemAddedToShoppingCart(firstCartId, customerId, shoes, now), ct);
        await host.Append(firstCartId, new ShoppingCartEvent.ShoppingCartCheckedOut(firstCartId, now), ct);
        await host.Append(secondCartId, new ProductItemAddedToShoppingCart(secondCartId, customerId, shoes, now), ct);

        (await customerShoppingCarts.CurrentOf(customerId, ct)).ShouldBe(secondCartId);
        (await customerShoppingCarts.CountOf(customerId, ct)).ShouldBe(2);
    }

    [Fact]
    public async Task AnotherCustomersCartIsNotCounted()
    {
        var otherCustomerId = Guid.NewGuid();
        var otherCartId = ShoppingCartId.Of(otherCustomerId, 1).Value;

        await host.Append(otherCartId, new ProductItemAddedToShoppingCart(otherCartId, otherCustomerId, shoes, now), ct);

        (await customerShoppingCarts.CurrentOf(customerId, ct)).ShouldBeNull();
        (await customerShoppingCarts.CountOf(customerId, ct)).ShouldBe(0);
    }
}
