using Carts.Api.Requests;
using Carts.ShoppingCarts;
using Xunit;
using static System.Net.HttpStatusCode;
using static Carts.Api.Tests.ShoppingCarts.Scenarios;
using static Carts.Api.Tests.ShoppingCarts.ShoppingCartsApi;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.ShoppingCarts.Confirming;

public class ConfirmShoppingCartTests(ApiFixture fixture): ApiTest(fixture)
{
    private readonly Guid clientId = Guid.CreateVersion7();
    private readonly ProductItemRequest product = new(Guid.CreateVersion7(), 1);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ConfirmingAnEmptyCart_Succeeds() =>
        API.Given(OpenShoppingCart(clientId))
            .When(ConfirmShoppingCart(0))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAConfirmedEmptyCart_ShowsItConfirmed() =>
        API.Given(OpenShoppingCart(clientId), ConfirmShoppingCart(0))
            .When(Eventually(GetShoppingCart(1)))
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new
                    {
                        Id = ctx.CreatedId<Guid>(),
                        ClientId = clientId,
                        Status = ShoppingCartStatus.Confirmed,
                        ProductItems = Array.Empty<object>(),
                        Version = 1
                    }),
                    ETag(WeakETag(1)))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ConfirmingACartWithProducts_Succeeds() =>
        API.Given(CartWithProduct(clientId, product))
            .When(ConfirmShoppingCart(1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ConfirmingACartWithAStaleVersion_IsRejected() =>
        API.Given(CartWithProduct(clientId, product))
            .When(ConfirmShoppingCart(0))
            .Then([ExpectResponse(PreconditionFailed)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAConfirmedCart_ShowsItConfirmed() =>
        API.Given(CartWithProduct(clientId, product), ConfirmShoppingCart(1))
            .When(Eventually(GetShoppingCart(2)))
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new
                    {
                        Id = ctx.CreatedId<Guid>(),
                        ClientId = clientId,
                        Status = ShoppingCartStatus.Confirmed,
                        ProductItems = new[]
                        {
                            new
                            {
                                ProductItem = new
                                {
                                    ProductId = product.ProductId!.Value,
                                    Quantity = 1
                                },
                                ProductId = product.ProductId!.Value,
                                Quantity = 1,
                                 ApiFixture.UnitPrice
                            }
                        },
                        Version = 2
                    }),
                    ETag(WeakETag(2)))
            ], TestContext.Current.CancellationToken);
}
