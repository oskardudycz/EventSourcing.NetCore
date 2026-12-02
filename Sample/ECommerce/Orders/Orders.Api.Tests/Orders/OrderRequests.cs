using System.Net.Http.Json;
using Ogooreck.API;
using Orders.Api.Requests.Carts;
using static Ogooreck.API.ApiSpecification;

namespace Orders.Api.Tests.Orders;

public static class OrderRequests
{
    public static TestStep InitializeOrder(InitOrderRequest request) =>
        Request((client, context) =>
            client.PostAsJsonAsync("/api/Orders/", request, context.CancellationToken));
}
