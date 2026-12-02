using Ogooreck.API;
using OptimisticConcurrency.Immutable.ShoppingCarts;
using static Ogooreck.API.ApiSpecification;
using static OptimisticConcurrency.KurrentDB.Tests.ShoppingCarts.Fixtures;

namespace OptimisticConcurrency.KurrentDB.Tests.ShoppingCarts;

public static class ShoppingCartRequests
{
    public static TestStep OpenShoppingCart(string apiPrefix, Guid clientId) =>
        Post(ShoppingCartsUrl(apiPrefix, clientId));

    public static TestStep GetShoppingCart(string apiPrefix, Guid clientId, Guid? cartId = null) =>
        Get(ctx => ShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()));

    public static TestStep AddProductItem(
        string apiPrefix, Guid clientId, ProductItemRequest product, int? version = null, Guid? cartId = null) =>
        Post(ctx => ShoppingCartProductItemsUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()),
            new AddProductRequest(product), IfMatch(version));

    public static TestStep RemoveProductItem(
        string apiPrefix, Guid clientId, Guid productId, int? version = null, Guid? cartId = null) =>
        Delete(ctx => ShoppingCartProductItemUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>(), productId),
            IfMatch(version));

    public static TestStep ConfirmShoppingCart(
        string apiPrefix, Guid clientId, int? version = null, Guid? cartId = null) =>
        Post(ctx => ConfirmShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()),
            body: null, IfMatch(version));

    public static TestStep CancelShoppingCart(
        string apiPrefix, Guid clientId, int? version = null, Guid? cartId = null) =>
        Delete(ctx => ShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()), IfMatch(version));

    private static RequestOptions? IfMatch(int? version) =>
        version is { } expectedVersion ? new() { Headers = [("If-Match", WeakETag(expectedVersion))] } : null;
}
