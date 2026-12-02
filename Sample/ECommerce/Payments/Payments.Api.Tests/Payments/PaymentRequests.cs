using System.Net.Http.Json;
using Ogooreck.API;
using Payments.Api.Requests.Carts;
using static Ogooreck.API.ApiSpecification;

namespace Payments.Api.Tests.Payments;

public static class PaymentRequests
{
    public static TestStep RequestPayment(RequestPaymentRequest request) =>
        Request((client, context) =>
            client.PostAsJsonAsync("/api/Payments/", request, context.CancellationToken));
}
