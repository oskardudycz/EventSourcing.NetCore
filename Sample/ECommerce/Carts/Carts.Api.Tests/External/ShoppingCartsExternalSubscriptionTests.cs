using Carts.External;
using Carts.Messaging;
using Core.Testing;
using Shouldly;
using Xunit;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.Api.Tests.External;

public class ShoppingCartsExternalSubscriptionTests(ShoppingCartsStore store): IClassFixture<ShoppingCartsStore>
{
    private readonly ShoppingCartSummaries summaries = new(store.Store);
    private readonly DummyExternalEventProducer published = new();
    private readonly Guid customerId = Guid.NewGuid();
    private readonly PricedProductItem pricedShoes = new(new ProductItem(Guid.NewGuid(), 2), 12.5);
    private readonly DateTimeOffset now = DateTimeOffset.UtcNow;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private string CartId => ShoppingCartId.Of(customerId, 1).Value;

    [Fact]
    public async Task ForwarderRefusesASummaryThatHasNotSeenTheEventSoTheStoreDeliversItAgain()
    {
        var forwarder = new ShoppingCartExternalEventForwarder(summaries, new MessageBus(published));
        var checkedOut = new ShoppingCartEvent.ShoppingCartCheckedOut(CartId, now);
        await summaries.Handle(new ProductItemAddedToShoppingCart(CartId, customerId, pricedShoes, now), 1, ct);

        await Should.ThrowAsync<InvalidOperationException>(() => forwarder.Handle(checkedOut, 2, ct));
        published.PublishedEvents.ShouldBeEmpty();

        await summaries.Handle(checkedOut, 2, ct);
        await forwarder.Handle(checkedOut, 2, ct);

        published.PublishedEvents.ShouldHaveSingleItem()
            .ShouldBeOfType<Carts.Messaging.ShoppingCartCheckedOut>()
            .ShouldBeEquivalentTo(new Carts.Messaging.ShoppingCartCheckedOut(CartId, customerId, [pricedShoes], 25, now));
    }

    [Fact]
    public async Task RedeliveredEventIsAppliedOnlyOnceToTheSummary()
    {
        var added = new ProductItemAddedToShoppingCart(CartId, customerId, pricedShoes, now);
        await summaries.Handle(added, 1, ct);

        await summaries.Handle(added, 1, ct);

        var summary = (await summaries.Get(CartId, ct)).ShouldNotBeNull();
        summary.ProductItems.ShouldBe([pricedShoes]);
        summary.TotalPrice.ShouldBe(25);
    }
}
