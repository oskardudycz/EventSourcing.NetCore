using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ECommerce.Api.Requests;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Api.Tests.ShoppingCarts;

public static class ShoppingCartsApi
{
    public static TestStep OpenShoppingCart(Guid clientId) =>
        Request((client, ctx) => client.PostAsJsonAsync("/api/ShoppingCarts",
            new OpenShoppingCartRequest(clientId), ctx.CancellationToken));

    public static TestStep AddProductItem(ProductItemRequest product, int version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/ShoppingCarts/{ctx.CreatedId<Guid>()}/products")
            {
                Content = JsonContent.Create(new AddProductRequest(product))
            };
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep RemoveProductItem(Guid productId, int quantity, decimal unitPrice, int version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Delete,
                $"/api/ShoppingCarts/{ctx.CreatedId<Guid>()}/products/{productId}" +
                $"?quantity={quantity}&unitPrice={unitPrice.ToString(CultureInfo.InvariantCulture)}");
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep ConfirmShoppingCart(int version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Put,
                $"/api/ShoppingCarts/{ctx.CreatedId<Guid>()}/confirmation");
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep CancelShoppingCart(int version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Delete,
                $"/api/ShoppingCarts/{ctx.CreatedId<Guid>()}");
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep GetShoppingCart(int version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Get,
                $"/api/ShoppingCarts/{ctx.CreatedId<Guid>()}");
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });
}
