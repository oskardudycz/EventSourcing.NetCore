using System.Text.Json;
using Shouldly;
using Warehouse.Products.RegisteringProduct;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Warehouse.Api.Tests.Products.ProductRequests;

namespace Warehouse.Api.Tests.Products.GettingProductDetails;

public class GetProductDetailsTests(WarehouseApi api)
{
    private readonly RegisterProductRequest product = new(Skus.Unique("IN"), "ValidName", "ValidDescription");
    private Guid productId;

    [Fact]
    public Task ReadingARegisteredProduct_ReturnsItsDetails() =>
        api.Given(RegisterProduct(product, id => productId = id))
            .When(GetProduct())
            .Then([
                ExpectResponse(OK,
                    Body(new { Sku = product.SKU, product.Name, product.Description }),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        body.RootElement.GetProperty("id").GetGuid().ShouldBe(productId);
                    }))
            ], TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(12)]
    [InlineData("not-a-guid")]
    public Task ReadingAProductWithAnInvalidId_IsNotFound(object invalidId) =>
        api.Given()
            .When(GetProduct(invalidId))
            .Then([ExpectError(NotFound)], TestContext.Current.CancellationToken);

    [Fact]
    public Task ReadingAnUnknownProduct_IsNotFound() =>
        api.Given()
            .When(GetProduct(Guid.CreateVersion7()))
            .Then([ExpectError(NotFound)], TestContext.Current.CancellationToken);
}
