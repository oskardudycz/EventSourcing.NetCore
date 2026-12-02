using System.Net.Http.Headers;
using System.Net.Http.Json;
using ApplicationLogic.KurrentDB.Immutable.ShoppingCarts;
using Bogus;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ApplicationLogic.KurrentDB.Tests.ShoppingCarts.Fixtures;
using static ApplicationLogic.KurrentDB.Tests.ShoppingCarts.Scenarios;
using static ApplicationLogic.KurrentDB.Tests.ShoppingCarts.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;

namespace ApplicationLogic.KurrentDB.Tests.ShoppingCarts;

public class ConfirmShoppingCartTests(ApiSpecification<Program> api): IClassFixture<ApiSpecification<Program>>
{

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task ConfirmingAMissingCart_IsNotFound(string apiPrefix) =>
        api.Given()
            .When(ConfirmShoppingCart(apiPrefix, ClientId, cartId: NotExistingShoppingCartId))
            .Then([ExpectError(NotFound)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task ConfirmingAnEmptyCart_IsRejected(string apiPrefix) =>
        api.Given(OpenShoppingCart(apiPrefix, ClientId))
            .When(ConfirmShoppingCart(apiPrefix, ClientId))
            .Then([ExpectError(Conflict)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task ConfirmingACartWithProducts_Succeeds(string apiPrefix) =>
        api.Given(CartWithProduct(apiPrefix, ClientId, ProductItem))
            .When(ConfirmShoppingCart(apiPrefix, ClientId))
            .Then([ExpectResponse(NoContent)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task ConfirmingAConfirmedCart_IsRejected(string apiPrefix) =>
        api.Given(ConfirmedCart(apiPrefix, ClientId, ProductItem))
            .When(ConfirmShoppingCart(apiPrefix, ClientId))
            .Then([ExpectError(Conflict)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task ConfirmingACanceledCart_IsRejected(string apiPrefix) =>
        api.Given(CanceledCart(apiPrefix, ClientId, ProductItem))
            .When(ConfirmShoppingCart(apiPrefix, ClientId))
            .Then([ExpectError(Conflict)], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task ReadingAConfirmedCart_Succeeds(string apiPrefix) =>
        api.Given(ConfirmedCart(apiPrefix, ClientId, ProductItem))
            .When(GetShoppingCart(apiPrefix, ClientId))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    private static readonly Faker Faker = new();

    private readonly Guid NotExistingShoppingCartId = Guid.CreateVersion7();

    private readonly Guid ClientId = Guid.CreateVersion7();

    private readonly ProductItemRequest ProductItem = new(Guid.CreateVersion7(), Faker.Random.Number(1, 500));
}
