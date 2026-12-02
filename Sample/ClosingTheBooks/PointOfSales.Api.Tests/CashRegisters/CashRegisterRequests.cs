using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace PointOfSales.Api.Tests.CashRegisters;

public static class CashRegisterRequests
{
    public static TestStep InitializeCashRegister(string cashRegisterId) =>
        Request((client, ctx) => client.PostAsync(
            $"/api/cash-registers/{cashRegisterId}", null, ctx.CancellationToken));

    public static TestStep OpenShift(string cashRegisterId, string cashierId) =>
        Request((client, ctx) => client.PostAsJsonAsync(
            $"/api/cash-registers/{cashRegisterId}/cashier-shifts",
            new OpenShiftRequest(cashierId), ctx.CancellationToken));

    public static TestStep CloseShift(string cashRegisterId, int shiftNumber, int version, decimal declaredTender) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/cash-registers/{cashRegisterId}/cashier-shifts/{shiftNumber}/close")
            {
                Content = JsonContent.Create(new CloseShiftRequest(declaredTender))
            };
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });
}
