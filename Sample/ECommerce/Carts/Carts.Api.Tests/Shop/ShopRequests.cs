using Microsoft.Net.Http.Headers;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.Shop;

public static class ShopRequests
{
    public const string Login = "/shop/login";

    public static TestStep OpenShop(Action<HttpRequestMessage, StepContext>? loggedIn = null) =>
        Get("/shop", new RequestOptions { Configure = (request, ctx) => loggedIn?.Invoke(request, ctx) });

    public static TestStep OpenShopWithCookie(string loginCookie) =>
        OpenShop((request, _) => SendCookies(request, ("customer", loginCookie)));

    public static TestStep LoginPage() =>
        Get(Login);

    public static TestStep LogIn(string name) =>
        Post(Login, new RequestOptions { Configure = (request, _) => request.Content = LogInForm(name) });

    public static TestStep LogOut() =>
        Post("/shop/logout");

    public static void SendCookies(HttpRequestMessage request, params (string Name, string Value)[] cookies) =>
        request.Headers.Add(HeaderNames.Cookie,
            string.Join("; ", cookies.Select(cookie => new CookieHeaderValue(cookie.Name, cookie.Value).ToString())));

    private static FormUrlEncodedContent LogInForm(string name) =>
        new([new KeyValuePair<string, string>("name", name)]);
}
