using Carts.External;
using Carts.Messaging;
using Core.Testing;
using Shouldly;
using Xunit;

namespace Carts.Api.Tests.External;

[Collection(ShoppingCartsHostCollection.Name)]
public class ShoppingCartExternalEventForwarderTests(ShoppingCartsHost host)
{
    private readonly Guid customerId = Guid.NewGuid();
    private readonly PricedProductItem pricedShoes = new(new ProductItem(Guid.NewGuid(), 2), 12.5);
    private readonly DateTimeOffset now = DateTimeOffset.Now;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task ForwarderRefusesASummaryThatHasNotSeenTheEventSoTheStoreDeliversItAgain()
    {
        var shoppingCartId = ShoppingCartId.Of(customerId, 1).Value;
        var summaries = host.Service<ShoppingCartSummaries>();
        var published = new DummyExternalEventProducer();
        var forwarder = new ShoppingCartExternalEventForwarder(summaries, new MessageBus(published));

        await summaries.Handle(
            new ShoppingCartEvent.ProductItemAddedToShoppingCart(shoppingCartId, customerId, pricedShoes, now), 0, ct);
        var checkedOut = new ShoppingCartEvent.ShoppingCartCheckedOut(shoppingCartId, now);

        await Should.ThrowAsync<InvalidOperationException>(() => forwarder.Handle(checkedOut, 1, ct));
        published.PublishedEvents.ShouldBeEmpty();

        await summaries.Handle(checkedOut, 1, ct);
        await forwarder.Handle(checkedOut, 1, ct);

        published.PublishedEvents.ShouldHaveSingleItem()
            .ShouldBeOfType<ShoppingCartCheckedOut>()
            .ShouldBeEquivalentTo(new ShoppingCartCheckedOut(shoppingCartId, customerId, [pricedShoes], 25, now));
    }
}
