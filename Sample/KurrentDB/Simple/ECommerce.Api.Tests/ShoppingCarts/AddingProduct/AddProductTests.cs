using ECommerce.Api.Requests;
using ECommerce.ShoppingCarts;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Api.Tests.ShoppingCarts.Scenarios;
using static ECommerce.Api.Tests.ShoppingCarts.ShoppingCartsApi;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Api.Tests.ShoppingCarts.AddingProduct;

public class AddProductTests(ApiFixture fixture): ApiTest(fixture)
{
    private readonly Guid clientId = Guid.CreateVersion7();
    private readonly ProductItemRequest product = new(Guid.CreateVersion7(), 1);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task AddingAProduct_Succeeds() =>
        API.Given(OpenShoppingCart(clientId))
            .When(AddProductItem(product, 0))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingACartAfterAddingAProduct_ShowsTheProduct() =>
        API.Given(CartWithProduct(clientId, product))
            .When(Eventually(GetShoppingCart(1)))
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new
                    {
                        Id = ctx.CreatedId<Guid>(),
                        ClientId = clientId,
                        Status = ShoppingCartStatus.Pending,
                        ProductItems = new[]
                        {
                            new
                            {
                                ProductId = product.ProductId!.Value,
                                Quantity = 1,
                                 ApiFixture.UnitPrice
                            }
                        },
                        Version = 1
                    }),
                    ETag(WeakETag(1)))
            ], TestContext.Current.CancellationToken);
}
