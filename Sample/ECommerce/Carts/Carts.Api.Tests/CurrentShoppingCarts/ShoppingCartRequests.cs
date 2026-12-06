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
        ProductsPage(() => customerId);

    public static TestStep ProductsPage(Func<Guid> customerId, Action<HttpRequestMessage>? loggedIn = null) =>
        Get(_ => $"/shop/customers/{customerId()}/products", Options(loggedIn));

    public static TestStep CartPage(Guid customerId) =>
        CartPage(() => customerId);

    public static TestStep CartPage(Func<Guid> customerId, Action<HttpRequestMessage>? loggedIn = null) =>
        Get(_ => $"/shop/customers/{customerId()}/cart", Options(loggedIn));

    public static TestStep AddToCartOnPage(Guid customerId, Guid productId, int quantity) =>
        AddToCartOnPage(() => customerId, productId, quantity);

    public static TestStep AddToCartOnPage(
        Func<Guid> customerId,
        Guid productId,
        int quantity,
        Action<HttpRequestMessage>? loggedIn = null
    ) =>
        Post(_ => $"/shop/customers/{customerId()}/cart/items",
            Options(loggedIn, ("productId", productId.ToString()), ("quantity", quantity.ToString())));

    public static TestStep RemoveFromCartOnPage(Guid customerId, Guid productId, int quantity, long version) =>
        Post($"/shop/customers/{customerId}/cart/items/{productId}/remove",
            Options(null, ("quantity", quantity.ToString()), ("version", version.ToString())));

    public static TestStep CheckOutOnPage(Guid customerId, long version) =>
        Post(CheckOutPage(customerId), new RequestOptions { Configure = (request, _) => request.Content = CheckOutForm(version) });

    public static string CheckOutPage(Guid customerId) =>
        $"/shop/customers/{customerId}/cart/checkout";

    public static FormUrlEncodedContent CheckOutForm(long version) =>
        new([new KeyValuePair<string, string>("version", version.ToString())]);

    private static RequestOptions Options(Action<HttpRequestMessage>? loggedIn, params (string Name, string Value)[] fields) =>
        new()
        {
            Configure = (request, _) =>
            {
                loggedIn?.Invoke(request);
                if (fields.Length > 0)
                    request.Content = new FormUrlEncodedContent(
                        fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value)));
            }
        };
}
