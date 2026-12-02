using Ogooreck.API;
using OptimisticConcurrency.Immutable.ShoppingCarts;
using static Ogooreck.API.ApiSpecification;
using static OptimisticConcurrency.KurrentDB.Tests.ShoppingCarts.ShoppingCartRequests;

namespace OptimisticConcurrency.KurrentDB.Tests.ShoppingCarts;

public static class Scenarios
{
    public static TestStep[] CartWithProduct(
        string apiPrefix, Guid clientId, ProductItemRequest product, int version) =>
    [
        OpenShoppingCart(apiPrefix, clientId),
        AddProductItem(apiPrefix, clientId, product, version)
    ];

    public static TestStep[] ConfirmedCart(
        string apiPrefix, Guid clientId, ProductItemRequest product, int version) =>
        Scenario(CartWithProduct(apiPrefix, clientId, product, version),
            ConfirmShoppingCart(apiPrefix, clientId, version + 1));

    public static TestStep[] CanceledCart(
        string apiPrefix, Guid clientId, ProductItemRequest product, int version) =>
        Scenario(CartWithProduct(apiPrefix, clientId, product, version),
            CancelShoppingCart(apiPrefix, clientId, version + 1));
}
