using System.Text.Json;
using Ogooreck.API;
using Shouldly;
using Warehouse.Products.RegisteringProduct;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Warehouse.Api.Tests.Products.ProductRequests;

namespace Warehouse.Api.Tests.Products.GettingProducts;

public class GetProductsTests
{
    private readonly WarehouseApi api;
    private readonly List<Guid> productIds = [];
    private readonly string skuNumber = Skus.UniqueNumber();
    private readonly RegisterProductRequest[] products;

    public GetProductsTests(WarehouseApi api)
    {
        this.api = api;
        products =
        [
            new($"ZX{skuNumber}1", "ValidName", "ValidDescription"),
            new($"AD{skuNumber}2", "OtherValidName", "OtherValidDescription"),
            new($"BH{skuNumber}3", "AnotherValid", "AnotherValidDescription")
        ];
    }

    private TestStep[] RegisteredProducts => products.Select(product =>
        RegisterProduct(product, id => productIds.Add(id))).ToArray();

    [Fact]
    public Task ListingProducts_ReturnsTheRegisteredProducts() =>
        api.Given(RegisteredProducts)
            .When(GetProducts($"?filter={skuNumber}"))
            .Then([
                ExpectResponse(OK,
                    Body(products.Select(product => new { Sku = product.SKU, product.Name }).ToArray()),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        body.RootElement.EnumerateArray().Select(product => product.GetProperty("id").GetGuid())
                            .ShouldBe(productIds);
                    }))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task FilteringProducts_ReturnsOnlyTheMatchingProduct() =>
        api.Given(RegisteredProducts)
            .When(GetProducts($"?filter={products[0].SKU![1..]}"))
            .Then([
                ExpectResponse(OK,
                    Body(new[] { new { Sku = products[0].SKU, products[0].Name } }),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        body.RootElement[0].GetProperty("id").GetGuid().ShouldBe(productIds[0]);
                    }))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task ReadingTheSecondPage_ReturnsTheSecondProduct() =>
        api.Given(RegisteredProducts)
            .When(GetProducts($"?filter={skuNumber}&page=2&pageSize=1"))
            .Then([
                ExpectResponse(OK,
                    Body(new[] { new { Sku = products[1].SKU, products[1].Name } }),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        body.RootElement[0].GetProperty("id").GetGuid().ShouldBe(productIds[1]);
                    }))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task ReadingANegativePage_IsRejected() =>
        api.Given()
            .When(GetProducts("?page=-20"))
            .Then([ExpectError(BadRequest)], TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(0)]
    [InlineData(-20)]
    public Task ReadingWithANonpositivePageSize_IsRejected(int pageSize) =>
        api.Given()
            .When(GetProducts($"?pageSize={pageSize}"))
            .Then([ExpectError(BadRequest)], TestContext.Current.CancellationToken);
}
