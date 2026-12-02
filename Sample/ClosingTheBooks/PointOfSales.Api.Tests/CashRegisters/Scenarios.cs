using static PointOfSales.Api.Tests.CashRegisters.CashRegisterRequests;

namespace PointOfSales.Api.Tests.CashRegisters;

public static class Scenarios
{
    public static TestStep[] RegisteredCashRegister(string cashRegisterId) =>
    [
        InitializeCashRegister(cashRegisterId)
    ];

    public static TestStep[] OpenCashierShift(string cashRegisterId, string cashierId) =>
        Scenario(RegisteredCashRegister(cashRegisterId), OpenShift(cashRegisterId, cashierId));

    public static TestStep[] ClosedCashierShift(string cashRegisterId, string cashierId) =>
        Scenario(OpenCashierShift(cashRegisterId, cashierId), CloseShift(cashRegisterId, 1, 1, 100));
}
