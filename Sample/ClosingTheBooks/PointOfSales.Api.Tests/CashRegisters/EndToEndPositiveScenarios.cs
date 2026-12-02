using static System.Net.HttpStatusCode;
using static PointOfSales.Api.Tests.CashRegisters.CashRegisterRequests;
using static PointOfSales.Api.Tests.CashRegisters.Scenarios;

namespace PointOfSales.Api.Tests.CashRegisters;

public class EndToEndPositiveScenarios(ApiSpecification<Program> api): IClassFixture<ApiSpecification<Program>>
{
    private readonly string cashRegisterId = Guid.CreateVersion7().ToString();
    private readonly string cashierId = Guid.CreateVersion7().ToString();

    [Fact]
    public Task OpeningTheFirstShift_ReturnsItsLocation() =>
        api.Given(RegisteredCashRegister(cashRegisterId))
            .When(OpenShift(cashRegisterId, cashierId))
            .Then([
                ExpectResponse(Created, Location(location => location.StartsWith(
                    $"/api/cash-registers/{cashRegisterId}/cashier-shifts/1", StringComparison.Ordinal)))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task OpeningAnotherShiftWhileOneIsOpen_IsRejected() =>
        api.Given(OpenCashierShift(cashRegisterId, cashierId))
            .When(OpenShift(cashRegisterId, Guid.CreateVersion7().ToString()))
            .Then([ExpectError(PreconditionFailed)], TestContext.Current.CancellationToken);

    [Fact]
    public Task ClosingAnOpenShift_Succeeds() =>
        api.Given(OpenCashierShift(cashRegisterId, cashierId))
            .When(CloseShift(cashRegisterId, 1, 1, 100))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    public Task OpeningAShiftAfterClosingThePreviousOne_ReturnsTheNextShiftLocation() =>
        api.Given(ClosedCashierShift(cashRegisterId, cashierId))
            .When(OpenShift(cashRegisterId, cashierId))
            .Then([
                ExpectResponse(Created, Location(location => location.StartsWith(
                    $"/api/cash-registers/{cashRegisterId}/cashier-shifts/2", StringComparison.Ordinal)))
            ], TestContext.Current.CancellationToken);
}
