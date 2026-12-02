using System.Text.Json;
using ECommerce.Api.Requests;
using ECommerce.ShoppingCarts;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Api.Tests.ShoppingCarts.Scenarios;
using static ECommerce.Api.Tests.ShoppingCarts.ShoppingCartsApi;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Api.Tests.ShoppingCarts.Opening;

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
                    ETag(WeakETag(0)))], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingANewCart_ShowsItPending() =>
        API.Given(OpenShoppingCart(clientId))
            .When(Eventually(GetShoppingCart(0)))
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        ClientId = clientId,
                        Status = ShoppingCartStatus.Pending,
                        ProductItems = Array.Empty<object>(),
                        Version = 0
                    }),
                    ETag(WeakETag(0)),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        var requestedId = Guid.Parse(response.RequestMessage!.RequestUri!.Segments.Last());
                        body.RootElement.GetProperty("id").GetGuid().ShouldBe(requestedId);
                    }))
            ], TestContext.Current.CancellationToken);
}
