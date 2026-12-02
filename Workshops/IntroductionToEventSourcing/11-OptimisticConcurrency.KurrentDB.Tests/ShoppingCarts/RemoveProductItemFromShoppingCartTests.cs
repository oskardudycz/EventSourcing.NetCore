using System.Net.Http.Headers;
using System.Net.Http.Json;
using Bogus;
using Ogooreck.API;
using OptimisticConcurrency.Immutable.ShoppingCarts;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static OptimisticConcurrency.KurrentDB.Tests.ShoppingCarts.Fixtures;
using static OptimisticConcurrency.KurrentDB.Tests.ShoppingCarts.Scenarios;
using static OptimisticConcurrency.KurrentDB.Tests.ShoppingCarts.ShoppingCartRequests;

namespace OptimisticConcurrency.KurrentDB.Tests.ShoppingCarts;

public class RemoveProductItemFromShoppingCartTests(ApiSpecification<Program> api): IClassFixture<ApiSpecification<Program>>
{

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task RemovingAProductFromAMissingCart_IsNotFound(string apiPrefix) =>
        api.Given()
            .When(RemoveProductItem(apiPrefix, ClientId, ProductItem.ProductId!.Value, version: -1, cartId: NotExistingShoppingCartId))
            .Then([ExpectError(NotFound)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task RemovingAProductFromAnEmptyCart_IsRejected(string apiPrefix) =>
        api.Given(OpenShoppingCart(apiPrefix, ClientId))
            .When(RemoveProductItem(apiPrefix, ClientId, ProductItem.ProductId!.Value, version: 0))
            .Then([ExpectError(Conflict)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task RemovingAProductFromACart_Succeeds(string apiPrefix) =>
        api.Given(CartWithProduct(apiPrefix, ClientId, ProductItem, 0))
            .When(RemoveProductItem(apiPrefix, ClientId, ProductItem.ProductId!.Value, version: 1))
            .Then([ExpectResponse(NoContent, ETag(WeakETag(2)))], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task RemovingAProductWithAnOutdatedVersion_IsRejected(string apiPrefix) =>
        api.Given(CartWithProduct(apiPrefix, ClientId, ProductItem, 0))
            .When(RemoveProductItem(apiPrefix, ClientId, ProductItem.ProductId!.Value, version: 0))
            .Then([ExpectError(PreconditionFailed)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task RemovingAProductWithoutAVersion_IsRejected(string apiPrefix) =>
        api.Given(CartWithProduct(apiPrefix, ClientId, ProductItem, 0))
            .When(RemoveProductItem(apiPrefix, ClientId, ProductItem.ProductId!.Value))
            .Then([ExpectError(PreconditionFailed)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task RemovingAProductThatIsNotInTheCart_IsRejected(string apiPrefix) =>
        api.Given(CartWithProduct(apiPrefix, ClientId, ProductItem, 0))
            .When(RemoveProductItem(apiPrefix, ClientId, NotExistingProductItem.ProductId!.Value, version: 1))
            .Then([ExpectError(Conflict)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task RemovingAProductFromACanceledCart_IsRejected(string apiPrefix) =>
        api.Given(CanceledCart(apiPrefix, ClientId, ProductItem, 0))
            .When(RemoveProductItem(apiPrefix, ClientId, ProductItem.ProductId!.Value, version: 2))
            .Then([ExpectError(Conflict)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task RemovingAProductFromAConfirmedCart_IsRejected(string apiPrefix) =>
        api.Given(ConfirmedCart(apiPrefix, ClientId, ProductItem, 0))
            .When(RemoveProductItem(apiPrefix, ClientId, ProductItem.ProductId!.Value, version: 2))
            .Then([ExpectError(Conflict)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task ReadingACartWithProducts_Succeeds(string apiPrefix) =>
        api.Given(CartWithProduct(apiPrefix, ClientId, ProductItem, 0))
            .When(GetShoppingCart(apiPrefix, ClientId))
            .Then([ExpectResponse(OK, ETag(WeakETag(1)))], TestContext.Current.CancellationToken);

    private static readonly Faker Faker = new();

    private readonly Guid NotExistingShoppingCartId = Guid.CreateVersion7();

    private readonly Guid ClientId = Guid.CreateVersion7();

    private readonly ProductItemRequest ProductItem = new(Guid.CreateVersion7(), Faker.Random.Number(1, 500));

    private readonly ProductItemRequest NotExistingProductItem = new(Guid.CreateVersion7(), 1);
}
