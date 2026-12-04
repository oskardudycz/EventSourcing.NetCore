using Carts.Messaging;
using Xunit;
using static System.Net.HttpStatusCode;
using static Carts.Api.Tests.CurrentShoppingCarts.ShoppingCartRequests;
using static Carts.Messaging.ShoppingCartEvent;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.GettingCart;

public class CartsTests(ApiFixture fixture): ApiTest(fixture)
{
    private readonly Time time = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly Guid shoes = Guid.NewGuid();
    private readonly Guid shirt = Guid.NewGuid();

    private string CartId => ShoppingCartId.Of(customerId, 1).Value;

    [Fact]
    public Task FirstProduct_StartsTheCartWithItsPriceAndTotal() =>
        API.Given(Cart(Added(shoes, 2, 50)))
            .When(GetCart(customerId))
            .Then([
                ExpectResponse(OK,
                    ETag(WeakETag(0)),
                    Body(new
                    {
                        shoppingCartId = CartId,
                        customerId,
                        lines = new[] { new { productId = shoes, quantity = 2, unitPrice = 50.0 } },
                        totalPrice = 100.0,
                        checkedOut = false
                    }))
            ], ct);

    [Fact]
    public Task AddingTheSameProductAgain_AddsToItsLine() =>
        API.Given(Cart(Added(shoes, 2, 50), Added(shirt, 1, 30), Added(shoes, 1, 50)))
            .When(GetCart(customerId))
            .Then([
                ExpectResponse(OK,
                    ETag(WeakETag(2)),
                    Body(new
                    {
                        lines = new[]
                        {
                            new { productId = shoes, quantity = 3, unitPrice = 50.0 },
                            new { productId = shirt, quantity = 1, unitPrice = 30.0 }
                        },
                        totalPrice = 180.0
                    }))
            ], ct);

    [Fact]
    public Task RemovingPartOfAProduct_LowersItsQuantity() =>
        API.Given(Cart(Added(shoes, 2, 50), Removed(shoes, 1, 50)))
            .When(GetCart(customerId))
            .Then([
                ExpectResponse(OK, Body(new { lines = new[] { new { productId = shoes, quantity = 1, unitPrice = 50.0 } } }))
            ], ct);

    [Fact]
    public Task RemovingTheRestOfAProduct_DropsItsLine() =>
        API.Given(Cart(Added(shoes, 2, 50), Removed(shoes, 1, 50), Removed(shoes, 1, 50)))
            .When(GetCart(customerId))
            .Then([ExpectResponse(OK, Body(new { lines = Array.Empty<object>(), totalPrice = 0.0 }))], ct);

    [Fact]
    public Task ChangedPrice_ShowsTheNewPriceAndTotal() =>
        API.Given(Cart(Added(shoes, 2, 50), new ProductItemPriceChanged(CartId, shoes, 50, 60, time.Now)))
            .When(GetCart(customerId))
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        lines = new[] { new { productId = shoes, quantity = 2, unitPrice = 60.0 } },
                        totalPrice = 120.0
                    }))
            ], ct);

    [Fact]
    public Task CheckedOutCart_IsNoLongerShown() =>
        API.Given(Cart(Added(shoes, 2, 50), new ShoppingCartEvent.ShoppingCartCheckedOut(CartId, time.Now)))
            .When(GetCart(customerId))
            .Then([ExpectError(NotFound)], ct);

    private Ogooreck.API.TestStep Cart(params ShoppingCartEvent[] events) =>
        AppendToStream(ShoppingCartFacade.MapToStreamId(CartId), events.Cast<object>().ToArray());

    private ProductItemAddedToShoppingCart Added(Guid productId, int quantity, double unitPrice) =>
        new(CartId, customerId, new PricedProductItem(new ProductItem(productId, quantity), unitPrice), time.Now);

    private ProductItemRemovedFromShoppingCart Removed(Guid productId, int quantity, double unitPrice) =>
        new(CartId, new PricedProductItem(new ProductItem(productId, quantity), unitPrice), time.Now);
}
