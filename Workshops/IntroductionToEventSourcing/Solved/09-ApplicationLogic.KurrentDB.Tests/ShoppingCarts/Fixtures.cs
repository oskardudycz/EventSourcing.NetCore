using System.Net.Http.Headers;
using System.Net.Http.Json;
using ApplicationLogic.KurrentDB.Immutable.ShoppingCarts;
using Ogooreck.API;
using Shouldly;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;

namespace ApplicationLogic.KurrentDB.Tests.ShoppingCarts;

public static class Fixtures
{

    public static string ClientsUrl(string apiPrefix, Guid clientId) =>
        $"/api/{apiPrefix}/clients/{clientId}/";

    public static string ShoppingCartsUrl(string apiPrefix, Guid clientId) =>
        $"{ClientsUrl(apiPrefix, clientId)}shopping-carts/";

    public static string ShoppingCartUrl(string apiPrefix, Guid clientId, Guid shoppingCartId) =>
        $"{ShoppingCartsUrl(apiPrefix, clientId)}{shoppingCartId}/";

    public static string ConfirmShoppingCartUrl(string apiPrefix, Guid clientId, Guid shoppingCartId) =>
        $"{ShoppingCartUrl(apiPrefix, clientId, shoppingCartId)}confirm";

    public static string ShoppingCartProductItemsUrl(string apiPrefix, Guid clientId, Guid shoppingCartId) =>
        $"{ShoppingCartUrl(apiPrefix, clientId, shoppingCartId)}product-items/";

    public static string ShoppingCartProductItemUrl(
        string apiPrefix, Guid clientId, Guid shoppingCartId, Guid productId, int quantity = 1, decimal unitPrice = 100) =>
        $"{ShoppingCartProductItemsUrl(apiPrefix, clientId, shoppingCartId)}{productId}?unitPrice={unitPrice}&quantity={quantity}";
}
