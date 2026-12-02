using System.Text.Json;
using Carts.Api.Requests;
using Carts.ShoppingCarts;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Carts.Api.Tests.ShoppingCarts.Scenarios;
using static Carts.Api.Tests.ShoppingCarts.ShoppingCartsApi;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.ShoppingCarts.Canceling;

public class CancelShoppingCartTests(ApiFixture fixture): ApiTest(fixture)
{
    private readonly Guid clientId = Guid.CreateVersion7();

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task CancelingAnOpenCart_Succeeds() =>
        API.Given(OpenShoppingCart(clientId))
            .When(CancelShoppingCart(1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingACanceledCart_ShowsItCanceled() =>
        API.Given(OpenShoppingCart(clientId), CancelShoppingCart(1))
            .When(Eventually(GetShoppingCart(2)))
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        ClientId = clientId,
                        Status = ShoppingCartStatus.Canceled,
                        ProductItems = Array.Empty<object>(),
                        Version = 2
                    }),
                    ETag(WeakETag(2)),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        var requestedId = Guid.Parse(response.RequestMessage!.RequestUri!.Segments.Last());
                        body.RootElement.GetProperty("id").GetGuid().ShouldBe(requestedId);
                    }))
            ], TestContext.Current.CancellationToken);
}
