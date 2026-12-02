using System.Text.Json;
using Carts.Api.Requests;
using Carts.ShoppingCarts;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Carts.Api.Tests.ShoppingCarts.Scenarios;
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
            .When(Eventually(GetShoppingCart(1)))
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        ClientId = clientId,
                        Status = ShoppingCartStatus.Pending,
                        ProductItems = Array.Empty<object>(),
                        Version = 1
                    }),
                    ETag(WeakETag(1)),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        var requestedId = Guid.Parse(response.RequestMessage!.RequestUri!.Segments.Last());
                        body.RootElement.GetProperty("id").GetGuid().ShouldBe(requestedId);
                    }))
            ], TestContext.Current.CancellationToken);
}
