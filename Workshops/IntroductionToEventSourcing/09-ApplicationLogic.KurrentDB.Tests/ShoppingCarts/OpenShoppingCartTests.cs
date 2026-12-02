using System.Net.Http.Headers;
using System.Net.Http.Json;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ApplicationLogic.KurrentDB.Tests.ShoppingCarts.Fixtures;
using static ApplicationLogic.KurrentDB.Tests.ShoppingCarts.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;

namespace ApplicationLogic.KurrentDB.Tests.ShoppingCarts;

public class OpenShoppingCartTests(ApiSpecification<Program> api): IClassFixture<ApiSpecification<Program>>
{

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task OpeningACart_ReturnsItsLocation(string apiPrefix) =>
        api.Given()
            .When(OpenShoppingCart(apiPrefix, ClientId))
            .Then([
                ExpectResponse(
                    Created,
                    Location(location => location.StartsWith(ShoppingCartsUrl(apiPrefix, ClientId), StringComparison.Ordinal))
                )
            ], TestContext.Current.CancellationToken);

    [Theory]
    [Trait("Category", "SkipCI")]
    [InlineData("immutable")]
    [InlineData("mutable")]
    [InlineData("mixed")]
    public Task ReadingANewCart_Succeeds(string apiPrefix) =>
        api.Given(OpenShoppingCart(apiPrefix, ClientId))
            .When(GetShoppingCart(apiPrefix, ClientId))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    private readonly Guid ClientId = Guid.CreateVersion7();
}
