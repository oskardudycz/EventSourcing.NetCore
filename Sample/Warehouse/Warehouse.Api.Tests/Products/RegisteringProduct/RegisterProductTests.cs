using Warehouse.Products.RegisteringProduct;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Warehouse.Api.Tests.Products.ProductRequests;

namespace Warehouse.Api.Tests.Products.RegisteringProduct;

public class RegisterProductTests(WarehouseApi api)
{
    private const string ValidName = "VALID_NAME";
    private const string ValidDescription = "VALID_DESCRIPTION";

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
        var request = new RegisterProductRequest(Skus.Unique("AA"), ValidName, ValidDescription);
        return api.Given(RegisterProduct(request))
            .When(RegisterProduct(request))
            .Then([ExpectError(Forbidden)], TestContext.Current.CancellationToken);
    }

    public static TheoryData<RegisterProductRequest> ValidRequests =>
    [
        new RegisterProductRequest(Skus.Unique("CC"), ValidName, ValidDescription),
        new RegisterProductRequest(Skus.Unique("DD"), ValidName, null)
    ];

    public static TheoryData<RegisterProductRequest> InvalidRequests =>
    [
        new RegisterProductRequest(null, ValidName, ValidDescription),
        new RegisterProductRequest("INVALID_SKU", ValidName, ValidDescription),
        new RegisterProductRequest(Skus.Unique("CC"), null, ValidDescription)
    ];
}
