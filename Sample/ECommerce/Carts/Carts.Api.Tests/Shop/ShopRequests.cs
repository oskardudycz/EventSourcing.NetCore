using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.Shop;

public static class ShopRequests
{
    public const string Login = "/shop/login";

    public static TestStep OpenShop(Action<HttpRequestMessage>? loggedIn = null) =>
        Get("/shop", new RequestOptions { Configure = (request, _) => loggedIn?.Invoke(request) });

    public static TestStep OpenShopWithCookie(string loginCookie) =>
        OpenShop(request => request.Headers.Add("Cookie", $"customer={loginCookie}"));

    public static TestStep LoginPage() =>
        Get(Login);

    public static TestStep LogIn(string name) =>
        Post(Login, new RequestOptions { Configure = (request, _) => request.Content = LogInForm(name) });

    public static TestStep LogOut() =>
        Post("/shop/logout");

    public static FormUrlEncodedContent LogInForm(string name) =>
        new([new KeyValuePair<string, string>("name", name)]);
}
