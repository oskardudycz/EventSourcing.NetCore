using Carts.Api.Requests;
using Ogooreck.API;
using static Carts.Api.Tests.ShoppingCarts.ShoppingCartsApi;

namespace Carts.Api.Tests.ShoppingCarts;

public static class Scenarios
{
    public static TestStep[] CartWithProduct(Guid clientId, ProductItemRequest product) =>
    [
        OpenShoppingCart(clientId),
        AddProductItem(product, 1)
    ];
}
