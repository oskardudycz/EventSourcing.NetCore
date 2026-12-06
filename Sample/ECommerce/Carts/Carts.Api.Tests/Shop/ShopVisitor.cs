using Microsoft.Net.Http.Headers;
using Ogooreck.API;
using Shouldly;
using static Carts.Api.Tests.CurrentShoppingCarts.ShoppingCartRequests;
using static Carts.Api.Tests.Shop.ShopRequests;

namespace Carts.Api.Tests.Shop;

public static class ShopVisitor
{
    public static TestStep LogsInAs(string name) => LogIn(name);

    public static TestStep ComesBack() => OpenShop(SendsTheirCookies);

    public static TestStep OpensTheirProducts() => ProductsPage(CustomerId, SendsTheirCookies);

    public static TestStep AddsToCart(Guid productId) => AddToCartOnPage(CustomerId, productId, 1, SendsTheirCookies);

    public static TestStep ChecksOutOnTheCartPage(long version) =>
        CheckOutOnPage(CustomerId, version, SendsTheirCookies);

    public static TestStep OpensTheCartPage() => CartPage(CustomerId, SendsTheirCookies);

    public static string TheirProductsPage(StepContext ctx)
    {
        var login = ctx.Responses.LastOrDefault(response =>
            response.RequestMessage?.Method == HttpMethod.Post
            && response.RequestMessage.RequestUri?.AbsolutePath == Login);
        login.ShouldNotBeNull("The login response");
        login.Headers.Location.ShouldNotBeNull("The Location of the login response");

        var productsPage = login.Headers.Location.OriginalString.Split('?', ';')[0];
        productsPage.ShouldMatch("^/shop/customers/[^/]+/products$", "The page the login opened");
        return productsPage;
    }

    public static Guid CustomerId(StepContext ctx) =>
        Guid.Parse(TheirProductsPage(ctx).Split('/')[3]);

    private static void SendsTheirCookies(HttpRequestMessage request, StepContext ctx)
    {
        var cookies = ctx.Responses
            .SelectMany(response => response.Headers.TryGetValues(HeaderNames.SetCookie, out var setCookies)
                ? SetCookieHeaderValue.ParseList(setCookies.ToList())
                : [])
            .GroupBy(cookie => cookie.Name.Value)
            .Select(sameName => sameName.Last())
            .Where(cookie => cookie.Expires is null || cookie.Expires > DateTimeOffset.UtcNow)
            .Select(cookie => (cookie.Name.Value!, cookie.Value.Value!))
            .ToArray();

        if (cookies.Length > 0)
            SendCookies(request, cookies);
    }
}
