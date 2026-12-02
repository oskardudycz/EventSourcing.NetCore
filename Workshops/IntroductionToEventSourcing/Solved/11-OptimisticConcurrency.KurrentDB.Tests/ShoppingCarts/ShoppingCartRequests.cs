using System.Net.Http.Headers;
using System.Net.Http.Json;
using Ogooreck.API;
using OptimisticConcurrency.Immutable.ShoppingCarts;
using static Ogooreck.API.ApiSpecification;
using static OptimisticConcurrency.KurrentDB.Tests.ShoppingCarts.Fixtures;

namespace OptimisticConcurrency.KurrentDB.Tests.ShoppingCarts;

public static class ShoppingCartRequests
{
    public static TestStep OpenShoppingCart(string apiPrefix, Guid clientId) =>
        Request((client, ctx) => client.PostAsync(
            ShoppingCartsUrl(apiPrefix, clientId), null, ctx.CancellationToken));

    public static TestStep GetShoppingCart(string apiPrefix, Guid clientId, Guid? cartId = null) =>
        Request((client, ctx) => client.GetAsync(
            ShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()), ctx.CancellationToken));

    public static TestStep AddProductItem(
        string apiPrefix, Guid clientId, ProductItemRequest product, int? version = null, Guid? cartId = null) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                ShoppingCartProductItemsUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()))
            {
                Content = JsonContent.Create(new AddProductRequest(product))
            };
            if (version is { } expectedVersion)
                request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(expectedVersion)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep RemoveProductItem(
        string apiPrefix, Guid clientId, Guid productId, int? version = null, Guid? cartId = null) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Delete,
                ShoppingCartProductItemUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>(), productId));
            if (version is { } expectedVersion)
                request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(expectedVersion)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep ConfirmShoppingCart(
        string apiPrefix, Guid clientId, int? version = null, Guid? cartId = null) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                ConfirmShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()));
            if (version is { } expectedVersion)
                request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(expectedVersion)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep CancelShoppingCart(
        string apiPrefix, Guid clientId, int? version = null, Guid? cartId = null) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Delete,
                ShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()));
            if (version is { } expectedVersion)
                request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(expectedVersion)));
            return client.SendAsync(request, ctx.CancellationToken);
        });
}
