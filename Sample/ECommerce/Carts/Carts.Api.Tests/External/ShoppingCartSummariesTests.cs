using Carts.Messaging;
using Xunit;
using static Carts.Messaging.ShoppingCartEvent;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.External;

public class ShoppingCartSummariesTests(ApiFixture fixture): ApiTest(fixture)
{
    private const double UnitPrice = 12.5;

    private readonly Time time = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly ProductItem shirt = new(Guid.NewGuid(), 3);

    private string CartId => ShoppingCartId.Of(customerId, 1).Value;
    private PricedProductItem PricedShoes => new(shoes, UnitPrice);
    private PricedProductItem PricedShirt => new(shirt, UnitPrice);

    [Fact]
    public Task CheckingOutTheFirstProduct_PublishesTheCustomersSummary() =>
        API.Given(Cart(Added(PricedShoes)))
            .When(Cart(CheckedOut()))
            .Then([ExpectPublished(Summary([PricedShoes], 25))], ct);

    [Fact]
    public Task CheckingOutTwoProducts_SumsTheirPrices() =>
        API.Given(Cart(Added(PricedShoes), Added(PricedShirt)))
            .When(Cart(CheckedOut()))
            .Then([ExpectPublished(Summary([PricedShoes, PricedShirt], 62.5))], ct);

    [Fact]
    public Task CheckingOutTheSameProductAddedTwice_MergesItsQuantities() =>
        API.Given(Cart(Added(PricedShoes), Added(PricedShoes)))
            .When(Cart(CheckedOut()))
            .Then([
                ExpectPublished(Summary([new PricedProductItem(new ProductItem(shoes.ProductId, 4), UnitPrice)], 50))
            ], ct);

    [Fact]
    public Task CheckingOutAfterARemovedProduct_SubtractsItsPrice() =>
        API.Given(Cart(
                Added(PricedShoes),
                Added(PricedShirt),
                new ProductItemRemovedFromShoppingCart(CartId, PricedShoes, time.Now)))
            .When(Cart(CheckedOut()))
            .Then([ExpectPublished(Summary([PricedShirt], 37.5))], ct);

    [Fact]
    public Task CheckingOutAfterAPriceChange_UsesTheNewPriceInTheTotal() =>
        API.Given(Cart(
                Added(PricedShoes),
                Added(PricedShirt),
                new ProductItemPriceChanged(CartId, shoes.ProductId, UnitPrice, 15, time.Now)))
            .When(Cart(CheckedOut()))
            .Then([ExpectPublished(Summary([new PricedProductItem(shoes, 15), PricedShirt], 67.5))], ct);

    private Ogooreck.API.TestStep Cart(params ShoppingCartEvent[] events) =>
        AppendToStream(ShoppingCartFacade.MapToStreamId(CartId), events.Cast<object>().ToArray());

    private ProductItemAddedToShoppingCart Added(PricedProductItem productItem) =>
        new(CartId, customerId, productItem, time.Now);

    private ShoppingCartEvent.ShoppingCartCheckedOut CheckedOut() =>
        new(CartId, time.Now);

    private Carts.Messaging.ShoppingCartCheckedOut Summary(PricedProductItem[] productItems, double totalPrice) =>
        new(CartId, customerId, productItems, totalPrice, time.Now);
}
