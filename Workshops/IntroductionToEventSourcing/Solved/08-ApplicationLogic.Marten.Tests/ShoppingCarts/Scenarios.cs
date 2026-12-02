using ApplicationLogic.Marten.Immutable.ShoppingCarts;
using Ogooreck.API;
using static ApplicationLogic.Marten.Tests.ShoppingCarts.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;

namespace ApplicationLogic.Marten.Tests.ShoppingCarts;

public static class Scenarios
{
    public static TestStep[] CartWithProduct(
        string apiPrefix, Guid clientId, ProductItemRequest product) =>
    [
        OpenShoppingCart(apiPrefix, clientId),
        AddProductItem(apiPrefix, clientId, product)
    ];

    public static TestStep[] ConfirmedCart(
        string apiPrefix, Guid clientId, ProductItemRequest product) =>
        Scenario(CartWithProduct(apiPrefix, clientId, product),
            ConfirmShoppingCart(apiPrefix, clientId));

    public static TestStep[] CanceledCart(
        string apiPrefix, Guid clientId, ProductItemRequest product) =>
        Scenario(CartWithProduct(apiPrefix, clientId, product),
            CancelShoppingCart(apiPrefix, clientId));
}
