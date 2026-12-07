using Ogooreck.API;
using Shouldly;
using static Carts.Api.Tests.CurrentShoppingCarts.ShoppingCartRequests;
using static Carts.Api.Tests.Shop.ShopRequests;

namespace Carts.Api.Tests.Shop;

public static class ShopVisitor
{
    public static TestStep LogsInAs(string name) => LogIn(name);

    public static TestStep ComesBack() => OpenShop(sendCookies: true);

    public static TestStep OpensTheirProducts() => ProductsPage(CustomerId, sendCookies: true);

    public static TestStep AddsToCart(Guid productId) => AddToCartOnPage(CustomerId, productId, 1, sendCookies: true);

    public static TestStep ChecksOutOnTheCartPage(long version) =>
        CheckOutOnPage(CustomerId, version, sendCookies: true);

    public static TestStep OpensTheCartPage() => CartPage(CustomerId, sendCookies: true);

    public static string TheirProductsPage(StepContext ctx) =>
        ProductsPageOpenedBy(ctx.ResponsesOf(HttpMethod.Post, Login).Last());

    public static string FirstBrowsersProductsPage(StepContext ctx) =>
        ProductsPageOpenedBy(ctx.ResponsesOf(HttpMethod.Post, Login).First());

    public static Guid CustomerId(StepContext ctx) =>
        Guid.Parse(TheirProductsPage(ctx).Split('/')[3]);

    private static string ProductsPageOpenedBy(HttpResponseMessage login)
    {
        login.Headers.Location.ShouldNotBeNull("The Location of the login response");

        var productsPage = login.Headers.Location.OriginalString.Split('?', ';')[0];
        productsPage.ShouldMatch("^/shop/customers/[^/]+/products$", "The page the login opened");
        return productsPage;
    }
}
