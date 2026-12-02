using System.Net.Http.Json;
using ApplicationLogic.KurrentDB.Immutable.ShoppingCarts;
using Ogooreck.API;
using static ApplicationLogic.KurrentDB.Tests.ShoppingCarts.Fixtures;
using static Ogooreck.API.ApiSpecification;

namespace ApplicationLogic.KurrentDB.Tests.ShoppingCarts;

public static class ShoppingCartRequests
{
    public static TestStep OpenShoppingCart(string apiPrefix, Guid clientId) =>
        Request((client, ctx) => client.PostAsync(
            ShoppingCartsUrl(apiPrefix, clientId), null, ctx.CancellationToken));

    public static TestStep GetShoppingCart(string apiPrefix, Guid clientId, Guid? cartId = null) =>
        Request((client, ctx) => client.GetAsync(
            ShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()), ctx.CancellationToken));

    public static TestStep AddProductItem(
        string apiPrefix, Guid clientId, ProductItemRequest product, Guid? cartId = null) =>
        Request((client, ctx) => client.PostAsJsonAsync(
            ShoppingCartProductItemsUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()),
            new AddProductRequest(product), ctx.CancellationToken));

    public static TestStep RemoveProductItem(
        string apiPrefix, Guid clientId, Guid productId, Guid? cartId = null) =>
        Request((client, ctx) => client.DeleteAsync(
            ShoppingCartProductItemUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>(), productId),
            ctx.CancellationToken));

    public static TestStep ConfirmShoppingCart(string apiPrefix, Guid clientId, Guid? cartId = null) =>
        Request((client, ctx) => client.PostAsync(
            ConfirmShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()), null,
            ctx.CancellationToken));

    public static TestStep CancelShoppingCart(string apiPrefix, Guid clientId, Guid? cartId = null) =>
        Request((client, ctx) => client.DeleteAsync(
            ShoppingCartUrl(apiPrefix, clientId, cartId ?? ctx.CreatedId<Guid>()), ctx.CancellationToken));
}
