using ECommerce.ShoppingCarts;
using Xunit;
using static System.Net.HttpStatusCode;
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
                    Body(ctx => new
                    {
                        Id = ctx.CreatedId<Guid>(),
                        ClientId = clientId,
                        Status = ShoppingCartStatus.Pending,
                        ProductItems = Array.Empty<object>(),
                        Version = 0
                    }),
                    ETag(WeakETag(0)))
            ], TestContext.Current.CancellationToken);
}
