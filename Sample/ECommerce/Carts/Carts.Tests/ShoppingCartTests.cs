using Carts.Messaging;
using Ogooreck.BusinessLogic;
using Shouldly;
using Xunit;
using static Carts.Messaging.ShoppingCartCommand;
using static Carts.Messaging.ShoppingCartEvent;
using ShoppingCartCheckedOut = Carts.Messaging.ShoppingCartEvent.ShoppingCartCheckedOut;

namespace Carts.Tests;

public class ShoppingCartTests
{
    private readonly DeciderSpecification<ShoppingCartCommand, ShoppingCartEvent, ShoppingCart> spec =
        Specification.For<ShoppingCartCommand, ShoppingCartEvent, ShoppingCart>(
            ShoppingCartDecider.Decide, ShoppingCart.Evolve, ShoppingCart.Initial);

    private static readonly Guid CustomerId = Guid.NewGuid();
    private readonly string shoppingCartId = ShoppingCartId.Of(CustomerId, 1).Value;
    private readonly ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly ProductItem shirt = new(Guid.NewGuid(), 1);
    private readonly DateTimeOffset now = DateTimeOffset.Now;

    [Fact]
    public void FirstProduct_StartsTheCart() =>
        spec.Given()
            .When(Add(shoes, 10))
            .Then(new ProductItemAddedToShoppingCart(
                shoppingCartId, CustomerId, new PricedProductItem(shoes, 10), now));

    [Fact]
    public void AddingAProductThatIsAlreadyInTheCart_KeepsTheUnitPriceOfItsLine() =>
        spec.Given(Added(shoes, 10))
            .When(Add(shoes, 12))
            .Then(new ProductItemAddedToShoppingCart(
                shoppingCartId, CustomerId, new PricedProductItem(shoes, 10), now));

    [Fact]
    public void RemovingAProduct_RecordsItAtTheUnitPriceOfItsLine()
    {
        var oneShoe = new ProductItem(shoes.ProductId, 1);

        spec.Given(Added(shoes, 10))
            .When(Remove(oneShoe))
            .Then(new ProductItemRemovedFromShoppingCart(shoppingCartId, new PricedProductItem(oneShoe, 10), now));
    }

    [Fact]
    public void RemovingMoreThanTheCartHolds_Throws() =>
        spec.Given(Added(shoes, 10))
            .When(Remove(new ProductItem(shoes.ProductId, 3)))
            .ThenThrows<InvalidOperationException>();

    [Fact]
    public void RemovingAProductThatIsNotInTheCart_Throws() =>
        spec.Given(Added(shoes, 10))
            .When(Remove(shirt))
            .ThenThrows<InvalidOperationException>();

    [Fact]
    public void CheckingOutWithUnchangedPrices_ChecksTheCartOut() =>
        spec.Given(Added(shoes, 10), Added(shirt, 5))
            .When(CheckOut(new() { [shoes.ProductId] = 10.0, [shirt.ProductId] = 5.0 }))
            .Then(new ShoppingCartCheckedOut(shoppingCartId, now));

    [Fact]
    public void CheckingOutAfterAPriceChanged_RecordsTheChangeInsteadOfCheckingOut() =>
        spec.Given(Added(shoes, 10), Added(shirt, 5))
            .When(CheckOut(new() { [shoes.ProductId] = 12.0, [shirt.ProductId] = 5.0 }))
            .Then(new ProductItemPriceChanged(shoppingCartId, shoes.ProductId, 10, 12, now));

    [Fact]
    public void CheckingOutAgainAtTheNewPrice_ChecksTheCartOut() =>
        spec.Given(Added(shoes, 10), new ProductItemPriceChanged(shoppingCartId, shoes.ProductId, 10, 12, now))
            .When(CheckOut(new() { [shoes.ProductId] = 12.0 }))
            .Then(new ShoppingCartCheckedOut(shoppingCartId, now));

    [Fact]
    public void CheckingOutAnEmptyCart_Throws() =>
        spec.Given(
                Added(shoes, 10),
                new ProductItemRemovedFromShoppingCart(shoppingCartId, new PricedProductItem(shoes, 10), now))
            .When(CheckOut([]))
            .ThenThrows<InvalidOperationException>();

    [Fact]
    public void CheckingOutACartThatDoesNotExist_Throws() =>
        spec.Given()
            .When(CheckOut([]))
            .ThenThrows<InvalidOperationException>();

    [Fact]
    public void CheckingOutACheckedOutCartAgain_RecordsNothing() =>
        spec.Given(Added(shoes, 10), new ShoppingCartCheckedOut(shoppingCartId, now))
            .When(CheckOut(new() { [shoes.ProductId] = 10.0 }))
            .Then(events => events.ShouldBeEmpty());

    [Fact]
    public void AddingToACheckedOutCart_Throws() =>
        spec.Given(Added(shoes, 10), new ShoppingCartCheckedOut(shoppingCartId, now))
            .When(Add(shirt, 5))
            .ThenThrows<InvalidOperationException>();

    private AddProductItemToShoppingCart Add(ProductItem productItem, double currentUnitPrice) =>
        new(shoppingCartId, CustomerId, productItem, currentUnitPrice, now);

    private RemoveProductItemFromShoppingCart Remove(ProductItem productItem) =>
        new(shoppingCartId, productItem, 0L, now);

    private CheckOutShoppingCart CheckOut(Dictionary<Guid, double> currentUnitPrices) =>
        new(shoppingCartId, 0L, currentUnitPrices, now);

    private ProductItemAddedToShoppingCart Added(ProductItem productItem, double unitPrice) =>
        new(shoppingCartId, CustomerId, new PricedProductItem(productItem, unitPrice), now);
}
