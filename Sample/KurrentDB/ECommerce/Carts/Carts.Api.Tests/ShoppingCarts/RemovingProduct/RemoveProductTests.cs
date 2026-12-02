using System.Text.Json;
using Carts.Api.Requests;
using Carts.ShoppingCarts;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Carts.Api.Tests.ShoppingCarts.Scenarios;
using static Carts.Api.Tests.ShoppingCarts.ShoppingCartsApi;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.ShoppingCarts.RemovingProduct;

public class RemoveProductTests(ApiFixture fixture): ApiTest(fixture)
{
    private readonly Guid clientId = Guid.CreateVersion7();
    private readonly ProductItemRequest product = new(Guid.CreateVersion7(), 10);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task RemovingSomeOfAProduct_Succeeds() =>
        API.Given(CartWithProduct(clientId, product))
            .When(RemoveProductItem(product.ProductId!.Value, 5, ApiFixture.UnitPrice, 1))
            .Then([ExpectResponse(NoContent)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingACartAfterRemovingSomeOfAProduct_ShowsTheRemainingQuantity() =>
        API.Given(CartWithProduct(clientId, product),
                RemoveProductItem(product.ProductId!.Value, 5, ApiFixture.UnitPrice, 1))
            .When(Eventually(GetShoppingCart(2)))
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        ClientId = clientId,
                        Status = ShoppingCartStatus.Pending,
                        ProductItems = new[]
                        {
                            new
                            {
                                ProductItem = new
                                {
                                    ProductId = product.ProductId!.Value,
                                    Quantity = 5
                                },
                                ProductId = product.ProductId!.Value,
                                Quantity = 5,
                                UnitPrice = ApiFixture.UnitPrice
                            }
                        },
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
