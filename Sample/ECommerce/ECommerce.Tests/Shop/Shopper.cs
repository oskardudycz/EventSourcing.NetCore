using Ogooreck.API;
using Shouldly;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests.Shop;

public sealed class Shopper(string name)
{
    private const string Login = "/shop/login";
    private static readonly RequestOptions WithCookies = new() { SendCookies = true };

    public TestStep LogsIn() =>
        Post(Login, Form(("name", name)));

    public static TestStep AddsToCart(Guid productId) =>
        Post(ctx => $"{Customer(ctx)}/cart/items",
            Form(("productId", productId.ToString()), ("quantity", "1")),
            WithCookies);

    public static TestStep ChecksOut() =>
        Post(ctx => $"{Customer(ctx)}/cart/checkout", Form(("version", "1")), WithCookies);

    public static TestStep OpensTheOrderPage() =>
        Get(ctx => ctx.ResponsesOf(HttpMethod.Post, $"{Customer(ctx)}/cart/checkout").Single()
            .Headers.Location!.OriginalString, WithCookies);

    private static string Customer(StepContext ctx)
    {
        var productsPage = ctx.ResponsesOf(HttpMethod.Post, Login).Last().Headers.Location;
        productsPage.ShouldNotBeNull("The Location of the login response");

        return productsPage.OriginalString[..^"/products".Length];
    }

    private static FormUrlEncodedContent Form(params (string Name, string Value)[] fields) =>
        new(fields.Select(field => new KeyValuePair<string, string>(field.Name, field.Value)));
}
