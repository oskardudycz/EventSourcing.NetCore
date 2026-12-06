using Ogooreck.API;
using Shouldly;
using Xunit;
using static Carts.Api.Tests.CurrentShoppingCarts.ShoppingCartRequests;
using static Carts.Api.Tests.Shop.ShopRequests;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.Shop;

public class ShopVisitor
{
    private const string LoginCookieName = "customer";
    private const string TempDataCookieName = ".AspNetCore.Mvc.CookieTempDataProvider";

    private string loginCookie = "";
    private string tempDataCookie = "";

    public string ProductsPage { get; private set; } = "";

    public Guid CustomerId
    {
        get
        {
            ProductsPage.ShouldMatch("^/shop/customers/[^/]+/products$", "The page the login opened");

            return Guid.Parse(ProductsPage.Split('/')[3]);
        }
    }

    public TestStep LogsInAs(string name) =>
        Request(async client =>
        {
            var response = await client.PostAsync(ShopRequests.Login, ShopRequests.LogInForm(name),
                TestContext.Current.CancellationToken);
            var cookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
                ? cookies.FirstOrDefault(setCookie => setCookie.StartsWith($"{LoginCookieName}="))
                : null;

            cookie.ShouldNotBeNull("The login cookie");
            loginCookie = cookie.Split(';')[0][(LoginCookieName.Length + 1)..];
            response.Headers.Location.ShouldNotBeNull("Location");
            ProductsPage = response.Headers.Location.OriginalString.Split('?', ';')[0];

            return response;
        });

    public TestStep ChecksOutOnTheCartPage(long version) =>
        Request(async client =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post, CheckOutPage(CustomerId))
            {
                Content = CheckOutForm(version)
            };
            LoggedIn(request);
            var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            var cookie = response.Headers.TryGetValues("Set-Cookie", out var cookies)
                ? cookies.FirstOrDefault(setCookie => setCookie.StartsWith($"{TempDataCookieName}="))
                : null;

            tempDataCookie = cookie == null ? "" : cookie.Split(';')[0][(TempDataCookieName.Length + 1)..];

            return response;
        });

    public TestStep OpensTheCartPage() =>
        CartPage(() => CustomerId,
            request => request.Headers.Add("Cookie",
                $"{LoginCookieName}={loginCookie}; {TempDataCookieName}={tempDataCookie}"));

    public TestStep AddsToCart(Guid productId) =>
        AddToCartOnPage(() => CustomerId, productId, 1, LoggedIn);

    public TestStep ComesBack() =>
        OpenShop(LoggedIn);

    public TestStep OpensTheirProducts() =>
        ProductsPage(() => CustomerId, LoggedIn);

    private void LoggedIn(HttpRequestMessage request) =>
        request.Headers.Add("Cookie", $"{LoginCookieName}={loginCookie}");
}
