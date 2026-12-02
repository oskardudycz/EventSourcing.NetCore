using ECommerce.Api.Requests;
using Ogooreck.API;
using static ECommerce.Api.Tests.ShoppingCarts.ShoppingCartsApi;

namespace ECommerce.Api.Tests.ShoppingCarts;

public static class Scenarios
{
    public static TestStep[] CartWithProduct(Guid clientId, ProductItemRequest product) =>
    [
        OpenShoppingCart(clientId),
        AddProductItem(product, 0)
    ];
}
