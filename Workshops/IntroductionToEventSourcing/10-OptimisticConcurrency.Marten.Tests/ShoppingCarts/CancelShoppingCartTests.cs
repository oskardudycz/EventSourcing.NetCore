using System.Net.Http.Headers;
using System.Net.Http.Json;
using Bogus;
using Ogooreck.API;
using OptimisticConcurrency.Immutable.ShoppingCarts;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static OptimisticConcurrency.Marten.Tests.ShoppingCarts.Fixtures;
using static OptimisticConcurrency.Marten.Tests.ShoppingCarts.Scenarios;
using static OptimisticConcurrency.Marten.Tests.ShoppingCarts.ShoppingCartRequests;

namespace OptimisticConcurrency.Marten.Tests.ShoppingCarts;

public class CancelShoppingCartTests(ApiSpecification<Program> api): IClassFixture<ApiSpecification<Program>>
{

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task CancelingAMissingCart_IsNotFound(string apiPrefix) =>
        api.Given()
            .When(CancelShoppingCart(apiPrefix, ClientId, version: 0, cartId: NotExistingShoppingCartId))
            .Then([ExpectError(NotFound)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task CancelingACartWithProducts_Succeeds(string apiPrefix) =>
        api.Given(CartWithProduct(apiPrefix, ClientId, ProductItem, 1))
            .When(CancelShoppingCart(apiPrefix, ClientId, version: 2))
            .Then([ExpectResponse(NoContent, ETag(WeakETag(3)))], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task CancelingACanceledCart_IsRejected(string apiPrefix) =>
        api.Given(CanceledCart(apiPrefix, ClientId, ProductItem, 1))
            .When(CancelShoppingCart(apiPrefix, ClientId, version: 3))
            .Then([ExpectError(Conflict)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task CancelingAConfirmedCart_IsRejected(string apiPrefix) =>
        api.Given(ConfirmedCart(apiPrefix, ClientId, ProductItem, 1))
            .When(CancelShoppingCart(apiPrefix, ClientId, version: 3))
            .Then([ExpectError(Conflict)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task ReadingACanceledCart_Succeeds(string apiPrefix) =>
        api.Given(CanceledCart(apiPrefix, ClientId, ProductItem, 1))
            .When(GetShoppingCart(apiPrefix, ClientId))
            .Then([ExpectResponse(OK, ETag(WeakETag(3)))], TestContext.Current.CancellationToken);

    private static readonly Faker Faker = new();

    private readonly Guid NotExistingShoppingCartId = Guid.CreateVersion7();

    private readonly Guid ClientId = Guid.CreateVersion7();

    private readonly ProductItemRequest ProductItem = new(Guid.CreateVersion7(), Faker.Random.Number(1, 500));
}
