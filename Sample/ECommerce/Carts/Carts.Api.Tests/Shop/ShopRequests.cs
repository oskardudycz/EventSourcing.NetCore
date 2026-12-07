using Microsoft.Net.Http.Headers;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.Shop;

public static class ShopRequests
{
    public const string Login = "/shop/login";

    public static TestStep OpenShop(bool sendCookies = false) =>
        Get("/shop", new RequestOptions { SendCookies = sendCookies });

    public static TestStep OpenShopWithCookie(string loginCookie) =>
        Get("/shop",
            new RequestOptions
            {
                Headers = [(HeaderNames.Cookie, new CookieHeaderValue("customer", loginCookie).ToString())]
            });

    public static TestStep LoginPage() =>
        Get(Login);

    public static TestStep LogIn(string name) =>
        Post(Login, new FormUrlEncodedContent([new KeyValuePair<string, string>("name", name)]));

    public static TestStep LogOut() =>
        Post("/shop/logout");
}
