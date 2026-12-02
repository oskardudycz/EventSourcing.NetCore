using Ogooreck.API;
using Warehouse.Products.RegisteringProduct;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Warehouse.Api.Tests.Products.ProductRequests;

namespace Warehouse.Api.Tests.Products.RegisteringProduct;

public class RegisterProductTests: IDisposable
{
    private readonly ApiSpecification<Program> api = For<Program>(_ => new WarehouseTestWebApplicationFactory());
    private const string validName = "VALID_NAME";
    private const string validDescription = "VALID_DESCRIPTION";

    [Theory]
    [MemberData(nameof(ValidRequests))]
    public Task RegisteringAValidProduct_Succeeds(RegisterProductRequest request) =>
        api.Given()
            .When(RegisterProduct(request))
            .Then([ExpectResponse(Created)], TestContext.Current.CancellationToken);

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public Task RegisteringAnInvalidProduct_IsRejected(RegisterProductRequest request) =>
        api.Given()
            .When(RegisterProduct(request))
            .Then([ExpectError(BadRequest)], TestContext.Current.CancellationToken);

    [Fact]
    public Task RegisteringAnExistingSku_IsForbidden()
    {
        var request = new RegisterProductRequest("AA2039485", validName, validDescription);
        return api.Given(RegisterProduct(request))
            .When(RegisterProduct(request))
            .Then([ExpectError(Forbidden)], TestContext.Current.CancellationToken);
    }

    public static TheoryData<RegisterProductRequest> ValidRequests =>
    [
        new RegisterProductRequest("CC12345678", validName, validDescription),
        new RegisterProductRequest("DD12345678", validName, null)
    ];

    public static TheoryData<RegisterProductRequest> InvalidRequests =>
    [
        new RegisterProductRequest(null, validName, validDescription),
        new RegisterProductRequest("INVALID_SKU", validName, validDescription),
        new RegisterProductRequest("CC12345678", null, validDescription)
    ];

    public void Dispose() => api.Dispose();
}
