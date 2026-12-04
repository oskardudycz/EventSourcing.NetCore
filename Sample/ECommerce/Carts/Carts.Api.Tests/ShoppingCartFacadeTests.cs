using Carts.CurrentCart;
using Carts.Messaging;
using Carts.Pricing;
using Core.Marten.Commands;
using Marten;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.Api.Tests;

public class ShoppingCartFacadeTests: IClassFixture<ShoppingCartsStore>
{
    private readonly IDocumentStore store;
    private readonly Guid customerId = Guid.NewGuid();
    private readonly string firstCartId;
    private readonly string secondCartId;
    private readonly ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly ProductItem shirt = new(Guid.NewGuid(), 3);
    private readonly DateTimeOffset now = DateTimeOffset.Now;
    private readonly PricesWithHook prices;
    private readonly ShoppingCartFacade shoppingCarts;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    public ShoppingCartFacadeTests(ShoppingCartsStore shoppingCartsStore)
    {
        store = shoppingCartsStore.Store;
        firstCartId = ShoppingCartId.Of(customerId, 1).Value;
        secondCartId = ShoppingCartId.Of(customerId, 2).Value;
        prices = new PricesWithHook(new Dictionary<Guid, double> { [shoes.ProductId] = 12.5, [shirt.ProductId] = 5 });
        shoppingCarts = new ShoppingCartFacade(
            new CommandHandler<string, ShoppingCart, ShoppingCartEvent>(
                store, ShoppingCartFacade.MapToStreamId, ShoppingCart.Initial, ShoppingCart.Evolve),
            new CustomerShoppingCarts(store),
            prices,
            new FakeTimeProvider(now)
        );
    }

    [Fact]
    public async Task TwoRequestsStartingTheSameCartEndUpInOneCart()
    {
        prices.BeforePricing = () => shoppingCarts.AddProductItem(customerId, shirt, ct);

        await shoppingCarts.AddProductItem(customerId, shoes, ct);

        (await StoredEvents(firstCartId)).ShouldBe([
            new ProductItemAddedToShoppingCart(firstCartId, customerId, new PricedProductItem(shirt, 5), now),
            new ProductItemAddedToShoppingCart(firstCartId, customerId, new PricedProductItem(shoes, 12.5), now)
        ]);
        (await StoredEvents(secondCartId)).ShouldBeEmpty();
    }

    private async Task<IReadOnlyList<object>> StoredEvents(string shoppingCartId)
    {
        await using var session = store.QuerySession();

        var events = await session.Events.FetchStreamAsync(ShoppingCartFacade.MapToStreamId(shoppingCartId), token: ct);

        return events.Select(@event => @event.Data).ToList();
    }

    private class PricesWithHook(IReadOnlyDictionary<Guid, double> unitPrices): IProductPriceCalculator
    {
        public Func<Task> BeforePricing { get; set; } = () => Task.CompletedTask;

        public PricedProductItem Calculate(ProductItem productItem)
        {
            var run = BeforePricing;
            BeforePricing = () => Task.CompletedTask;
            Task.Run(run).GetAwaiter().GetResult();

            return new PricedProductItem(productItem, unitPrices[productItem.ProductId]);
        }
    }
}
