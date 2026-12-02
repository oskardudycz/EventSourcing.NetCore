
namespace PointOfSales.Api.Tests.CashRegisters;

public static class CashRegisterRequests
{
    public static TestStep InitializeCashRegister(string cashRegisterId) =>
        Post($"/api/cash-registers/{cashRegisterId}");

    public static TestStep OpenShift(string cashRegisterId, string cashierId) =>
        Post($"/api/cash-registers/{cashRegisterId}/cashier-shifts", new OpenShiftRequest(cashierId));

    public static TestStep CloseShift(string cashRegisterId, int shiftNumber, int version, decimal declaredTender) =>
        Post($"/api/cash-registers/{cashRegisterId}/cashier-shifts/{shiftNumber}/close",
            new CloseShiftRequest(declaredTender), new() { Headers = [("If-Match", WeakETag(version))] });
}
