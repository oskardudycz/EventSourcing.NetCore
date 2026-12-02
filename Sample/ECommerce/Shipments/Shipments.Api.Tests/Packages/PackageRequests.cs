using System.Net.Http.Json;
using Ogooreck.API;
using Shipments.Packages.Requests;
using Shipments.Products;
using static Ogooreck.API.ApiSpecification;

namespace Shipments.Api.Tests.Packages;

public static class PackageRequests
{
    public static TestStep SendPackage(Guid orderId, List<ProductItem> products) =>
        Request((client, context) => client.PostAsJsonAsync(
            "/api/Shipments/", new SendPackage(orderId, products), context.CancellationToken));
}
