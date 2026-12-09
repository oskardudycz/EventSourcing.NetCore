using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Carts.CurrentShoppingCarts;
using Xunit;
using static System.Net.HttpStatusCode;
using static Carts.Api.Tests.Shop.ShopRequests;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests.Shop;

public abstract class ShopPagesTests(ApiFixture fixture): ApiTest(fixture)
{
    private const string Marty = "Marty McFly";

    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    public class LoggingIn(ApiFixture fixture): ShopPagesTests(fixture)
    {
        [Fact]
        public Task OpeningTheShopWithoutLoggingIn_RedirectsToTheLogin() =>
            API.Given()
                .When(OpenShop())
                .Then([ExpectResponse(Found, RedirectsTo("/shop/login"))], ct);

        [Fact]
        public Task OpeningTheLoginPage_AsksForTheCustomersName() =>
            API.Given()
                .When(LoginPage())
                .Then([ExpectResponse(OK, HtmlContaining("Your name", "Log in"))], ct);

        [Fact]
        public Task LoggingIn_OpensTheProductsPageAndRemembersTheCustomer() =>
            API.Given()
                .When(LogIn(Marty))
                .Then([
                    ExpectResponse(Found,
                        Location(location => Regex.IsMatch(location, "^/shop/customers/[0-9a-f-]{36}/products$")),
                        SetsCookie("customer"))
                ], ct);

        [Fact]
        public Task LoggingInTwiceUnderOneName_GivesTwoCustomers() =>
            API.Given(LogIn("Chloe"))
                .When(LogIn("Chloe"))
                .Then([
                    ExpectResponse(Found, ctx => [
                        Location(location =>
                            location != ShopVisitor.FirstBrowsersProductsPage(ctx)
                            && Guid.TryParse(location.Split('/')[3], out var customerId)
                            && customerId.Version == 4
                            && customerId != NameUuidFromBytes(Encoding.UTF8.GetBytes("chloe")))
                    ])
                ], ct);

        [Fact]
        public Task ComingBackInTheSameBrowser_KeepsTheCustomerId() =>
            API.Given(ShopVisitor.LogsInAs("Chloe"))
                .When(ShopVisitor.ComesBack())
                .Then([ExpectResponse(Found, ctx => [Location(ShopVisitor.TheirProductsPage(ctx))])], ct);

        [Fact]
        public Task ComingBack_KeepsTheCustomersCart() =>
            API.Given(
                    ShopVisitor.LogsInAs("Chloe"),
                    ShopVisitor.AddsToCart(DemoProducts.All()[0].Id),
                    ShopVisitor.ComesBack())
                .When(ShopVisitor.OpensTheirProducts())
                .Then([ExpectResponse(OK, HtmlContaining("Cart (1)"))], ct);

        [Fact]
        public Task LoggingIn_RemembersTheCustomerBeyondTheBrowserSession() =>
            API.Given()
                .When(LogIn(Marty))
                .Then([ExpectResponse(Found, SetsCookie("customer", "Max-Age=2592000"))], ct);

        [Fact]
        public Task OpeningTheShopWithACookieWithoutACustomerId_RedirectsToTheLogin() =>
            API.Given()
                .When(OpenShopWithCookie("Marty"))
                .Then([ExpectResponse(Found, RedirectsTo("/shop/login"))], ct);

        [Fact]
        public Task OpeningTheShopWithACookieWhoseCustomerIdIsNotAnId_RedirectsToTheLogin() =>
            API.Given()
                .When(OpenShopWithCookie("Marty:McFly"))
                .Then([ExpectResponse(Found, RedirectsTo("/shop/login"))], ct);
    }

    public class Header(ApiFixture fixture): ShopPagesTests(fixture)
    {
        [Fact]
        public Task OpeningAShopPage_ShowsWhoIsLoggedInAndHowToLogOut() =>
            API.Given(ShopVisitor.LogsInAs(Marty))
                .When(ShopVisitor.OpensTheirProducts())
                .Then([ExpectResponse(OK, HtmlContaining(Marty, "Log out"))], ct);

        [Fact]
        public Task OpeningAShopPage_LinksTheOrdersAndTheDeveloperTools() =>
            API.Given(ShopVisitor.LogsInAs(Marty))
                .When(ShopVisitor.OpensTheirProducts())
                .Then([
                    ExpectResponse(OK,
                        HtmlContaining(ctx => [
                            $"/shop/customers/{ShopVisitor.CustomerId(ctx)}/orders",
                            "Developer tools",
                            "href=\"http://localhost:3000\"",
                            "href=\"/carts/scalar/\"",
                            "href=\"/orders/scalar/\"",
                            "href=\"/payments/scalar/\"",
                            "href=\"/shipments/scalar/\"",
                            "href=\"http://localhost:3001\"",
                            "href=\"/sandbox/warehouse\"",
                            "href=\"/sandbox/payments\""
                        ]))
                ], ct);
    }

    public class LoggingOut(ApiFixture fixture): ShopPagesTests(fixture)
    {
        [Fact]
        public Task LoggingOut_ForgetsTheCustomerAndReturnsToTheLogin() =>
            API.Given()
                .When(LogOut())
                .Then([
                    ExpectResponse(Found,
                        RedirectsTo("/shop/login"),
                        SetsCookie("customer", "customer=;", "Expires=Thu, 01 Jan 1970"))
                ], ct);
    }

    private static Guid NameUuidFromBytes(byte[] name)
    {
        var hash = MD5.HashData(name);
        hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);

        return new Guid(hash, bigEndian: true);
    }
}
