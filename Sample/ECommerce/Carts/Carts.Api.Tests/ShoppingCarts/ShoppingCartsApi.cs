using System.Globalization;
using Carts.Api.Requests;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.ShoppingCarts;

public static class ShoppingCartsApi
{
    public static TestStep OpenShoppingCart(Guid clientId) =>
        Post("/api/ShoppingCarts", new OpenShoppingCartRequest(clientId));

    public static TestStep AddProductItem(ProductItemRequest product, int version) =>
        Post(ctx => $"/api/ShoppingCarts/{ctx.CreatedId<Guid>()}/products",
            new AddProductRequest(product), IfMatch(version));

    public static TestStep RemoveProductItem(Guid productId, int quantity, decimal unitPrice, int version) =>
        Delete(ctx => $"/api/ShoppingCarts/{ctx.CreatedId<Guid>()}/products/{productId}" +
                      $"?quantity={quantity}&unitPrice={unitPrice.ToString(CultureInfo.InvariantCulture)}",
            IfMatch(version));

    public static TestStep ConfirmShoppingCart(int version) =>
        Put(ctx => $"/api/ShoppingCarts/{ctx.CreatedId<Guid>()}/confirmation", IfMatch(version));

    public static TestStep CancelShoppingCart(int version) =>
        Delete(ctx => $"/api/ShoppingCarts/{ctx.CreatedId<Guid>()}", IfMatch(version));

    public static TestStep GetShoppingCart(int version) =>
        Get(ctx => $"/api/ShoppingCarts/{ctx.CreatedId<Guid>()}", IfMatch(version));

    public static TestStep GetCurrentShoppingCart(Guid customerId) =>
        Get($"/customers/{customerId}/shopping-carts/current");

    private static RequestOptions IfMatch(int version) =>
        new() { Headers = [("If-Match", WeakETag(version))] };
}
