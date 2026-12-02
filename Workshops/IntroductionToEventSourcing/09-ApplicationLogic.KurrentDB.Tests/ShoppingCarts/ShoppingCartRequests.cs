using ApplicationLogic.KurrentDB.Immutable.ShoppingCarts;
using Ogooreck.API;
using static ApplicationLogic.KurrentDB.Tests.ShoppingCarts.Fixtures;
using static Ogooreck.API.ApiSpecification;

namespace ApplicationLogic.KurrentDB.Tests.ShoppingCarts;

public static class ShoppingCartRequests
{
    public static TestStep OpenShoppingCart(string apiPrefix, Guid clientId) =>
        Post(ShoppingCartsUrl(apiPrefix, clientId));

    public static TestStep GetShoppingCart(string apiPrefix, Guid clientId, Guid? cartId = null) =>
        Get(ctx => ShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()));

    public static TestStep AddProductItem(
        string apiPrefix, Guid clientId, ProductItemRequest product, Guid? cartId = null) =>
        Post(ctx => ShoppingCartProductItemsUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()),
            new AddProductRequest(product));

    public static TestStep RemoveProductItem(
        string apiPrefix, Guid clientId, Guid productId, Guid? cartId = null) =>
        Delete(ctx => ShoppingCartProductItemUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>(), productId));

    public static TestStep ConfirmShoppingCart(string apiPrefix, Guid clientId, Guid? cartId = null) =>
        Post(ctx => ConfirmShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()));

    public static TestStep CancelShoppingCart(string apiPrefix, Guid clientId, Guid? cartId = null) =>
        Delete(ctx => ShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()));
}
