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
            {
                created?.Invoke(response.GetCreatedId<Guid>());
            }

            return response;
        });

    public static TestStep GetProduct() =>
        Request((client, ctx) => client.GetAsync(
            $"/api/products/{ctx.CreatedId<Guid>()}", ctx.CancellationToken));

    public static TestStep GetProduct(object id) =>
        Request((client, ctx) => client.GetAsync($"/api/products/{id}", ctx.CancellationToken));

    public static TestStep GetProducts(string? query = null) =>
        Request((client, ctx) => client.GetAsync($"/api/products/{query}", ctx.CancellationToken));
}
