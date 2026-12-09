using Microsoft.Playwright;
using Xunit;

namespace ECommerce.Tests.Shop;

public class ApiReferenceInBrowserTests: IClassFixture<Chromium>, IAsyncLifetime
{
    private readonly ShopInBrowser shop;
    private readonly Customer marty;

    public ApiReferenceInBrowserTests(ECommerceApps apps, Chromium chromium)
    {
        shop = new ShopInBrowser(apps, chromium);
        marty = new Customer(shop);
    }

    public ValueTask InitializeAsync() => new(shop.Open());

    [Theory]
    [InlineData("Scalar for carts: the web API and messages", "The customer's current shopping cart and its checkout")]
    [InlineData("Scalar for orders: the web API and messages", "The customer's orders: their status, canceling")]
    [InlineData("Scalar for payments: the web API and messages", "Checkout sessions at the payment provider")]
    public async Task ADeveloperOpensTheWebApiOfAnAppFromTheShopHeader(string link, string description)
    {
        await marty.LogsIn();

        await OpensFromTheHeader(link);

        await shop.ExpectPageShowing(description, shop.Url("/").TrimEnd('/'));
        shop.ExpectNoFailedResponses();
    }

    [Theory]
    [InlineData("Scalar for carts: the web API and messages", "shopping_carts",
        "When the customer checks out, it publishes ShoppingCartCheckedOut")]
    [InlineData("Scalar for orders: the web API and messages", "orders",
        "OrderSaga reacts to the checkout, the payment and the shipment")]
    [InlineData("Scalar for payments: the web API and messages", "payments",
        "The customer authorizes a payment on the provider's page")]
    public async Task ADeveloperOpensTheMessagesOfAnAppFromTheShopHeader(string link, string document, string description)
    {
        await marty.LogsIn();

        await OpensFromTheHeader(link);
        await shop.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"{document}: web API", Exact = true })
            .ClickAsync();
        await shop.Page.GetByRole(AriaRole.Option, new PageGetByRoleOptions { Name = $"{document}: messages", Exact = true })
            .ClickAsync();

        await shop.ExpectPageShowing(description);
        shop.ExpectNoFailedResponses();
    }

    [Fact]
    public async Task ADeveloperOpensTheMessagesOfShipmentsFromTheShopHeader()
    {
        await marty.LogsIn();

        await OpensFromTheHeader("Scalar for shipments: the messages");

        await shop.ExpectPageShowing("It sets aside products, sends packages through a fulfillment service");
        shop.ExpectNoFailedResponses();
    }

    private async Task OpensFromTheHeader(string link)
    {
        await shop.Page.GetByText("Developer tools", new PageGetByTextOptions { Exact = true }).ClickAsync();
        var page = await shop.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = link })
            .GetAttributeAsync("href");
        await shop.Page.GotoAsync(shop.Url(page!));
    }

    public ValueTask DisposeAsync() => shop.DisposeAsync();
}
