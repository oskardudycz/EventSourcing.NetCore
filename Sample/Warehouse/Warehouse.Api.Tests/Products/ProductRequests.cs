using System.Net.Http.Json;
using Ogooreck.API;
using Warehouse.Products.RegisteringProduct;
using static Ogooreck.API.ApiSpecification;

namespace Warehouse.Api.Tests.Products;

public static class ProductRequests
{
    public static TestStep RegisterProduct(RegisterProductRequest product, Action<Guid>? created = null) =>
        Request(async (client, ctx) =>
        {
            var response = await client.PostAsJsonAsync("/api/products", product, ctx.CancellationToken);
            if (response.IsSuccessStatusCode)
                created?.Invoke(response.GetCreatedId<Guid>());

            return response;
        });

    public static TestStep GetProduct() =>
        Get(ctx => $"/api/products/{ctx.CreatedId<Guid>()}");

    public static TestStep GetProduct(object id) =>
        Get($"/api/products/{id}");

    public static TestStep GetProducts(object query) =>
        Get("/api/products/", new() { Query = query });
}
