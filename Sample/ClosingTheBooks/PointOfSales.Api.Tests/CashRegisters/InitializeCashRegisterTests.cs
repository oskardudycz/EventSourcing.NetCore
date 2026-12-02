using static System.Net.HttpStatusCode;
using static PointOfSales.Api.Tests.CashRegisters.CashRegisterRequests;

namespace PointOfSales.Api.Tests.CashRegisters;

public class InitializeCashRegisterTests(ApiSpecification<Program> api): IClassFixture<ApiSpecification<Program>>
{
    private readonly string cashRegisterId = Guid.CreateVersion7().ToString();

    [Fact]
    public Task InitializingACashRegister_ReturnsItsLocation() =>
        api.Given()
            .When(InitializeCashRegister(cashRegisterId))
            .Then([
                ExpectResponse(Created, Location(location => location.StartsWith(
                    $"/api/cash-registers/{cashRegisterId}", StringComparison.Ordinal)))
            ], TestContext.Current.CancellationToken);
}
