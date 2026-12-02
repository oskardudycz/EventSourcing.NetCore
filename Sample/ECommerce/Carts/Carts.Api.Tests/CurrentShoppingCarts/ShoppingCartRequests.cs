using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.CurrentShoppingCarts;

public static class ShoppingCartRequests
{
    public static TestStep AddProductItem(Guid customerId, Guid productId, int quantity) =>
        AddProductItem(customerId, new { productId, quantity });

    public static TestStep AddProductItem(Guid customerId, object productItem) =>
        Post($"/customers/{customerId}/shopping-carts/current/product-items", productItem);

    public static TestStep RemoveProductItem(Guid customerId, Guid productId, int quantity, string ifMatch) =>
        Delete($"/customers/{customerId}/shopping-carts/current/product-items",
            new() { Query = new { productId, quantity }, Headers = [("If-Match", ifMatch)] });

    public static TestStep RemoveProductItem(Guid customerId, Guid productId, int quantity) =>
        Delete($"/customers/{customerId}/shopping-carts/current/product-items",
            new() { Query = new { productId, quantity } });

    public static TestStep CheckOut(Guid customerId, string ifMatch) =>
        Post($"/customers/{customerId}/shopping-carts/current/checkout",
            new RequestOptions { Headers = [("If-Match", ifMatch)] });

    public static TestStep CheckOut(Guid customerId) =>
        Post($"/customers/{customerId}/shopping-carts/current/checkout");

    public static TestStep GetCart(Guid customerId, string seenETag) =>
        Get($"/customers/{customerId}/shopping-carts/current",
            new() { Headers = [("If-None-Match", seenETag)] });

    public static TestStep GetCart(Guid customerId) =>
        Get($"/customers/{customerId}/shopping-carts/current");

    public static TestStep ProductsPage(Guid customerId) =>
        Get($"/shop/customers/{customerId}/products");

    public static TestStep CartPage(Guid customerId) =>
        Get($"/shop/customers/{customerId}/cart");

    public static TestStep AddToCartOnPage(Guid customerId, Guid productId, int quantity) =>
        Post($"/shop/customers/{customerId}/cart/items",
            Form(("productId", productId.ToString()), ("quantity", quantity.ToString())));

    public static TestStep RemoveFromCartOnPage(Guid customerId, Guid productId, int quantity, long version) =>
        Post($"/shop/customers/{customerId}/cart/items/{productId}/remove",
            Form(("quantity", quantity.ToString()), ("version", version.ToString())));

    public static TestStep CheckOutOnPage(Guid customerId, long version) =>
        Post($"/shop/customers/{customerId}/cart/checkout", Form(("version", version.ToString())));

    private static RequestOptions Form(params (string Name, string Value)[] fields) =>
        new()
        {
            Configure = (request, _) => request.Content = new FormUrlEncodedContent(
                fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value)))
        };
}
