using Carts.CurrentShoppingCarts;
using Carts.Messaging;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Carts.Api.Tests.CurrentShoppingCarts.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.CurrentShoppingCarts;

public abstract class ShoppingCartsApiTests: ApiTest
{
    private const string NotImplemented = "Not implemented: shopping carts module";

    private const string IfMatchNeedsTheVersion =
        "If-Match must hold the version of the cart you read, such as W/\"2\", from the cart's ETag.";

    private readonly ChangeablePrices prices = new();
    private readonly Time time = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly Guid shoes = Guid.NewGuid();
    private readonly ShoppingCartId cartId;

    private ShoppingCartsApiTests(ApiFixture fixture) : base(fixture) =>
        cartId = ShoppingCartId.Of(customerId, 1);

    private TestStep[] CartWithTwoShoes() =>
        [prices.PriceOf(shoes, 50), AddProductItem(customerId, shoes, 2)];

    private TestStep[] CheckedOutCart() =>
        [prices.PriceOf(shoes, 50), AddProductItem(customerId, shoes, 2), CheckOut(customerId, WeakETag(0))];

    private TestStep[] CartWhoseCheckoutFoundAChangedPrice() =>
    [
        prices.PriceOf(shoes, 50),
        AddProductItem(customerId, shoes, 2),
        prices.PriceOf(shoes, 60),
        Attempt(CheckOut(customerId, WeakETag(0)))
    ];

    private TestStep[] CartWithAChangedPrice() =>
        [prices.PriceOf(shoes, 50), AddProductItem(customerId, shoes, 2), prices.PriceOf(shoes, 60)];

    public class AddingProductItem(ApiFixture fixture): ShoppingCartsApiTests(fixture)
    {
        [Fact(Skip = NotImplemented)]
        public Task AddProductItem_Succeeds_WithFirstVersion_ForCustomerWithoutOpenCart() =>
            API.Given()
                .When(AddProductItem(customerId, shoes, 2))
                .Then([ExpectResponse(OK, ETag(WeakETag(0))), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task AddProductItem_Succeeds_WithNextVersion_ForOpenCart() =>
            API.Given(CartWithTwoShoes())
                .When(AddProductItem(customerId, shoes, 1))
                .Then([ExpectResponse(OK, ETag(WeakETag(1)))], ct);

        [Fact(Skip = NotImplemented)]
        public Task AddProductItem_Succeeds_ByStartingANewCart_AfterCheckout() =>
            API.Given(CheckedOutCart())
                .When(AddProductItem(customerId, shoes, 1))
                .Then([ExpectResponse(OK, ETag(WeakETag(0)))], ct);

        [Fact(Skip = NotImplemented)]
        public Task AddProductItem_Fails_WithBadRequest_ForZeroQuantity() =>
            API.Given()
                .When(AddProductItem(customerId, shoes, 0))
                .Then([ExpectError(BadRequest)], ct);

        [Fact(Skip = NotImplemented)]
        public Task AddProductItem_Fails_WithBadRequest_ForMissingProductId() =>
            API.Given()
                .When(AddProductItem(customerId, new { quantity = 2 }))
                .Then([ExpectError(BadRequest)], ct);
    }

    public class RemovingProductItem(ApiFixture fixture): ShoppingCartsApiTests(fixture)
    {
        [Fact(Skip = NotImplemented)]
        public Task RemoveProductItem_Succeeds_WithNextVersion_ForSomeOfTheQuantity() =>
            API.Given(CartWithTwoShoes())
                .When(RemoveProductItem(customerId, shoes, 1, WeakETag(0)))
                .Then([ExpectResponse(OK, ETag(WeakETag(1)))], ct);

        [Fact(Skip = NotImplemented)]
        public Task RemoveProductItem_Succeeds_ForAllOfTheQuantity() =>
            API.Given(CartWithTwoShoes())
                .When(RemoveProductItem(customerId, shoes, 2, WeakETag(0)))
                .Then([ExpectResponse(OK), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task RemoveProductItem_RecordsTheRemovalAtThePriceInTheCart_AfterTheProductsPriceChanged() =>
            API.Given(CartWithAChangedPrice())
                .When(RemoveProductItem(customerId, shoes, 1, WeakETag(0)))
                .Then([
                    ExpectResponse(OK),
                    ExpectAppended(new ShoppingCartEvent.ProductItemRemovedFromShoppingCart(
                        cartId.Value, new PricedProductItem(new ProductItem(shoes, 1), 50), time.Now))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task RemoveProductItem_Fails_WithNotFound_ForCustomerWithoutOpenCart() =>
            API.Given()
                .When(RemoveProductItem(customerId, shoes, 1, WeakETag(0)))
                .Then([ExpectError(NotFound)], ct);

        [Fact(Skip = NotImplemented)]
        public Task RemoveProductItem_Fails_WithConflict_ForProductNotInCart() =>
            API.Given(CartWithTwoShoes())
                .When(RemoveProductItem(customerId, Guid.NewGuid(), 1, WeakETag(0)))
                .Then([ExpectError(Conflict)], ct);

        [Fact(Skip = NotImplemented)]
        public Task RemoveProductItem_Fails_WithConflict_ForMoreThanInCart() =>
            API.Given(CartWithTwoShoes())
                .When(RemoveProductItem(customerId, shoes, 3, WeakETag(0)))
                .Then([ExpectError(Conflict)], ct);

        [Fact(Skip = NotImplemented)]
        public Task RemoveProductItem_Fails_WithPreconditionFailed_ForWrongETag() =>
            API.Given(CartWithTwoShoes())
                .When(RemoveProductItem(customerId, shoes, 1, WeakETag(999)))
                .Then([ExpectError(PreconditionFailed)], ct);

        [Fact(Skip = NotImplemented)]
        public Task RemoveProductItem_Fails_WithPreconditionRequired_ForMissingIfMatch() =>
            API.Given(CartWithTwoShoes())
                .When(RemoveProductItem(customerId, shoes, 1))
                .Then([ExpectError(PreconditionRequired, new { detail = IfMatchNeedsTheVersion })], ct);
    }

    public class CheckingOut(ApiFixture fixture): ShoppingCartsApiTests(fixture)
    {
        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Succeeds_WithAcceptedAndTheOrderStatusAsLocation_AndPublishesTheCheckedOutCart() =>
            API.Given(CartWithTwoShoes())
                .When(CheckOut(customerId, WeakETag(0)))
                .Then([
                    ExpectResponse(Accepted, Location($"/customers/{customerId}/orders/{customerId}-1")),
                    ExpectPublished(new ShoppingCartCheckedOut(
                        cartId.Value,
                        customerId,
                        [new PricedProductItem(new ProductItem(shoes, 2), 50)],
                        100,
                        time.Now))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Succeeds_WithTheNewPrices_AfterTheCustomerSawThem() =>
            API.Given(CartWhoseCheckoutFoundAChangedPrice())
                .When(CheckOut(customerId, WeakETag(1)))
                .Then([
                    ExpectResponse(Accepted),
                    ExpectPublished(new ShoppingCartCheckedOut(
                        cartId.Value,
                        customerId,
                        [new PricedProductItem(new ProductItem(shoes, 2), 60)],
                        120,
                        time.Now))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Fails_WithConflictAndTheNewVersion_ForChangedPrice() =>
            API.Given(CartWithAChangedPrice())
                .When(CheckOut(customerId, WeakETag(0)))
                .Then([ExpectResponse(Conflict, ETag(WeakETag(1))), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Fails_WithNotFound_ForCustomerWithoutOpenCart() =>
            API.Given()
                .When(CheckOut(customerId, WeakETag(0)))
                .Then([ExpectError(NotFound)], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Fails_WithNotFound_ForCartAlreadyCheckedOut() =>
            API.Given(CheckedOutCart())
                .When(CheckOut(customerId, WeakETag(1)))
                .Then([ExpectError(NotFound)], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Fails_WithPreconditionFailed_ForWrongETag() =>
            API.Given(CartWithTwoShoes())
                .When(CheckOut(customerId, WeakETag(999)))
                .Then([ExpectError(PreconditionFailed), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Fails_WithPreconditionFailed_ForANegativeVersionInIfMatch() =>
            API.Given(CartWithTwoShoes())
                .When(CheckOut(customerId, WeakETag(-1)))
                .Then([ExpectError(PreconditionFailed)], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Fails_WithPreconditionRequired_ForMissingIfMatch() =>
            API.Given(CartWithTwoShoes())
                .When(CheckOut(customerId))
                .Then([
                    ExpectError(PreconditionRequired, new { detail = IfMatchNeedsTheVersion }),
                    ExpectNothingPublished()
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Fails_WithPreconditionRequired_ForAnyVersionInIfMatch() =>
            API.Given(CartWithTwoShoes())
                .When(CheckOut(customerId, "*"))
                .Then([
                    ExpectError(PreconditionRequired, new { detail = IfMatchNeedsTheVersion }),
                    ExpectNothingPublished()
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Fails_WithBadRequest_ForAMalformedIfMatch() =>
            API.Given(CartWithTwoShoes())
                .When(CheckOut(customerId, "\"not-a-version\""))
                .Then([ExpectError(BadRequest, new { detail = IfMatchNeedsTheVersion })], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckOut_Fails_WithBadRequest_ForAnEmptyIfMatch() =>
            API.Given(CartWithTwoShoes())
                .When(CheckOut(customerId, ""))
                .Then([ExpectError(BadRequest)], ct);
    }

    public class GettingCart(ApiFixture fixture): ShoppingCartsApiTests(fixture)
    {
        [Fact(Skip = NotImplemented)]
        public Task GetCart_Succeeds_WithLinesTotalAndVersion() =>
            API.Given(CartWithTwoShoes())
                .When(GetCart(customerId))
                .Then([
                    ExpectResponse(OK,
                        ETag(WeakETag(0)),
                        Body(new
                        {
                            lines = new[] { new { productId = shoes, quantity = 2, unitPrice = 50.0 } },
                            totalPrice = 100.0
                        }))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetCart_Succeeds_WithTheNewPrice_AfterACheckoutFoundItChanged() =>
            API.Given(CartWhoseCheckoutFoundAChangedPrice())
                .When(GetCart(customerId))
                .Then([
                    ExpectResponse(OK, Body(new { lines = new[] { new { unitPrice = 60.0 } }, checkedOut = false }))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetCart_Succeeds_WithTheNewerCart_ForAClientThatSawAnOlderOne() =>
            API.Given(CartWhoseCheckoutFoundAChangedPrice())
                .When(GetCart(customerId, WeakETag(0)))
                .Then([ExpectResponse(OK, ETag(WeakETag(1)))], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetCart_AnswersNotModified_WhenNothingNewerArrivesBeforeTheDeadline() =>
            API.Given(CartWithTwoShoes())
                .When(GetCart(customerId, WeakETag(0)))
                .Then([ExpectResponse(NotModified, ETag(WeakETag(0)))], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetCart_Fails_WithNotFound_ForCustomerWithoutOpenCart() =>
            API.Given()
                .When(GetCart(customerId))
                .Then([ExpectError(NotFound)], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetCart_Fails_WithNotFound_AfterCheckout() =>
            API.Given(CheckedOutCart())
                .When(GetCart(customerId))
                .Then([ExpectError(NotFound)], ct);
    }

    public class CartPages: ShoppingCartsApiTests
    {
        private readonly DemoProducts.Product tShirt = DemoProducts.All()[0];
        private readonly string cart;

        public CartPages(ApiFixture fixture) : base(fixture) =>
            cart = $"/shop/customers/{customerId}/cart";

        [Fact(Skip = NotImplemented)]
        public Task TheProductsPageOffersEveryDemoProduct() =>
            API.Given()
                .When(ProductsPage(customerId))
                .Then([
                    ExpectResponse(OK,
                        HtmlContaining(DemoProducts.Names().Values.ToArray()),
                        HtmlContaining($"action=\"{cart}/items\""))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task AnEmptyCartSaysSo() =>
            API.Given()
                .When(CartPage(customerId))
                .Then([ExpectResponse(OK, HtmlContaining("Your cart is empty"))], ct);

        [Fact(Skip = NotImplemented)]
        public Task AddingAProductOnTheProductsPageOpensTheCart() =>
            API.Given()
                .When(AddToCartOnPage(customerId, tShirt.Id, 1))
                .Then([ExpectResponse(Found, RedirectsTo(cart))], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheCartPageListsTheAddedProductAndOffersCheckout() =>
            API.Given(AddToCartOnPage(customerId, tShirt.Id, 1))
                .When(CartPage(customerId))
                .Then([ExpectResponse(OK, HtmlContaining(tShirt.Name, "Check out"))], ct);

        [Fact(Skip = NotImplemented)]
        public Task RemovingAProductOnTheCartPageReturnsToTheCart() =>
            API.Given(AddToCartOnPage(customerId, tShirt.Id, 1))
                .When(RemoveFromCartOnPage(customerId, tShirt.Id, 1, 0))
                .Then([ExpectResponse(Found, RedirectsTo(cart))], ct);

        [Fact(Skip = NotImplemented)]
        public Task RemovingTheLastProductEmptiesTheCart() =>
            API.Given(
                    AddToCartOnPage(customerId, tShirt.Id, 1),
                    RemoveFromCartOnPage(customerId, tShirt.Id, 1, 0))
                .When(CartPage(customerId))
                .Then([ExpectResponse(OK, HtmlContaining("Your cart is empty"))], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckingOutOnTheCartPageOpensTheOrderPage() =>
            API.Given(AddToCartOnPage(customerId, tShirt.Id, 1))
                .When(CheckOutOnPage(customerId, 0))
                .Then([
                    ExpectResponse(Found, RedirectsTo($"/shop/customers/{customerId}/orders/{cartId.Tail}"))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task CheckingOutAfterAPriceChangeReturnsToTheCart() =>
            API.Given(AddToCartOnPage(customerId, tShirt.Id, 1), prices.PriceOf(tShirt.Id, 60))
                .When(CheckOutOnPage(customerId, 0))
                .Then([ExpectResponse(Found, RedirectsTo(cart))], ct);
    }

    public class ReceivingMessages(ApiFixture fixture): ShoppingCartsApiTests(fixture)
    {
        [Fact(Skip = NotImplemented)]
        public async Task CustomerCommandsArrivingOnTheBusAreRefused_BecauseOnlyTheCustomerSendsThem()
        {
            var command = new ShoppingCartCommand.AddProductItemToShoppingCart(
                cartId.Value, customerId, new ProductItem(shoes, 1), null, null);

            var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
                API.Given().When(Publish(command)).Then([], ct));

            exception.Message.ShouldContain(typeof(ShoppingCartCommand.AddProductItemToShoppingCart).FullName!);
        }
    }
}
