using Carts.Api.Tests.CurrentShoppingCarts;
using Carts.Messaging;
using Xunit;
using static System.Net.HttpStatusCode;
using static Carts.Api.Tests.CurrentShoppingCarts.ShoppingCartRequests;
using static Carts.Messaging.ShoppingCartEvent;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.CurrentCart;

public class CustomerShoppingCartsTests(ApiFixture fixture): ApiTest(fixture)
{
    private readonly ChangeablePrices prices = new();
    private readonly Time time = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly Guid shoes = Guid.NewGuid();

    [Fact]
    public Task AddingAProductWithoutCarts_StartsTheFirstCart() =>
        API.Given(prices.PriceOf(shoes, 10))
            .When(AddProductItem(customerId, shoes, 1))
            .Then([ExpectAppended(AddedTo(CartOf(customerId, 1), customerId))], ct);

    [Fact]
    public Task FirstProduct_MakesItsCartTheCurrentOne() =>
        API.Given(Cart(CartOf(customerId, 1), AddedTo(CartOf(customerId, 1), customerId)))
            .When(GetCart(customerId))
            .Then([ExpectResponse(OK, Body(new { shoppingCartId = CartOf(customerId, 1) }))], ct);

    [Fact]
    public Task AddingAProductAfterCheckout_StartsTheNextCart() =>
        API.Given(
                prices.PriceOf(shoes, 10),
                Cart(CartOf(customerId, 1), AddedTo(CartOf(customerId, 1), customerId), CheckedOut(CartOf(customerId, 1))))
            .When(AddProductItem(customerId, shoes, 1))
            .Then([ExpectAppended(AddedTo(CartOf(customerId, 2), customerId))], ct);

    [Fact]
    public Task NextCart_BecomesTheCurrentOne() =>
        API.Given(
                Cart(CartOf(customerId, 1), AddedTo(CartOf(customerId, 1), customerId), CheckedOut(CartOf(customerId, 1))),
                Cart(CartOf(customerId, 2), AddedTo(CartOf(customerId, 2), customerId)))
            .When(GetCart(customerId))
            .Then([ExpectResponse(OK, Body(new { shoppingCartId = CartOf(customerId, 2) }))], ct);

    [Fact]
    public Task AnotherCustomersCart_IsNotCounted()
    {
        var otherCustomerId = Guid.NewGuid();

        return API.Given(
                prices.PriceOf(shoes, 10),
                Cart(CartOf(otherCustomerId, 1), AddedTo(CartOf(otherCustomerId, 1), otherCustomerId)))
            .When(AddProductItem(customerId, shoes, 1))
            .Then([ExpectAppended(AddedTo(CartOf(customerId, 1), customerId))], ct);
    }

    private static string CartOf(Guid customerId, int cartNumber) =>
        ShoppingCartId.Of(customerId, cartNumber).Value;

    private static Ogooreck.API.TestStep Cart(string shoppingCartId, params ShoppingCartEvent[] events) =>
        AppendToStream(ShoppingCartFacade.MapToStreamId(shoppingCartId), events.Cast<object>().ToArray());

    private ProductItemAddedToShoppingCart AddedTo(string shoppingCartId, Guid cartCustomerId) =>
        new(shoppingCartId, cartCustomerId, new PricedProductItem(new ProductItem(shoes, 1), 10), time.Now);

    private ShoppingCartEvent.ShoppingCartCheckedOut CheckedOut(string shoppingCartId) =>
        new(shoppingCartId, time.Now);
}
