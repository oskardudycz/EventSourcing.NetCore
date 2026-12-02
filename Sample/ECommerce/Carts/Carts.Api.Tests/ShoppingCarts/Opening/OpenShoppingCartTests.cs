using System.Net.Mime;
using System.Text.Json.Nodes;
using Carts.ShoppingCarts;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Carts.Api.Tests.ShoppingCarts.ShoppingCartsApi;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.ShoppingCarts.Opening;

public class OpenShoppingCartTests(ApiFixture fixture): ApiTest(fixture)
{
    private readonly Guid clientId = Guid.CreateVersion7();

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task OpeningACart_ReturnsItsLocation() =>
        API.Given()
            .When(OpenShoppingCart(clientId))
            .Then([ExpectResponse(Created,
                    Location(location => location.StartsWith("/api/ShoppingCarts/", StringComparison.Ordinal)),
                    ETag(WeakETag(1)))], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingANewCart_ShowsItPending() =>
        API.Given(OpenShoppingCart(clientId))
            .When(GetShoppingCart(1))
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new
                    {
                        Id = ctx.CreatedId<Guid>(),
                        ClientId = clientId,
                        Status = ShoppingCartStatus.Pending,
                        ProductItems = Array.Empty<object>(),
                        Version = 1
                    }),
                    ETag(WeakETag(1)))
            ], TestContext.Current.CancellationToken);

    [Fact(Skip = "Not implemented: shopping carts module")]
    public Task TheRealErrorBodyMatchesTheDocumentedOne() =>
        API.Given()
            .When(GetCurrentShoppingCart(clientId))
            .Then([
                ExpectResponse(NotFound,
                    Body<JsonNode>(problem =>
                    {
                        problem["title"].ShouldNotBeNull();
                        problem["status"]!.GetValue<int>().ShouldBe(404);
                        problem["detail"].ShouldNotBeNull();
                        problem.AsObject().ShouldAllBe(field => field.Value != null);
                    }),
                    Satisfying(response =>
                        response.Content.Headers.ContentType?.MediaType.ShouldBe(MediaTypeNames.Application.ProblemJson)))
            ], TestContext.Current.CancellationToken);
}
