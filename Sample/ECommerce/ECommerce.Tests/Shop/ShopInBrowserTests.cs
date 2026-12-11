using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Shouldly;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace ECommerce.Tests.Shop;

public class ShopInBrowserTests: IClassFixture<Chromium>, IAsyncLifetime
{
    private readonly ShopInBrowser shop;
    private readonly Customer marty;
    private readonly WarehouseKeeper warehouse;

    public ShopInBrowserTests(ECommerceApps apps, Chromium chromium)
    {
        shop = new ShopInBrowser(apps, chromium);
        marty = new Customer(shop, "Marty McFly");
        warehouse = new WarehouseKeeper(shop);
    }

    public ValueTask InitializeAsync() => new(shop.Open());

    [Fact]
    public async Task BuyingTwoProductsAndPayingOnSandbox_CompletesOrder()
    {
        await marty.TypesTheirName();
        await shop.Screenshot("1-login");
        await marty.PressesLogIn();
        await shop.Screenshot("2-products");
        await marty.AddsToCart(0);
        await marty.AddsToCart(1);
        await shop.Screenshot("3-cart");
        await marty.ChecksOut();
        await shop.Screenshot("4-order-awaiting-payment");
        await marty.PaysNow();
        await marty.TypesTheTestCard();
        await shop.Screenshot("5-sandbox-checkout");
        await marty.Pays();
        await warehouse.SendsThePackageOf(marty, "6-sandbox-warehouse");
        await marty.WaitsUntilTheOrderIs("Completed");
        await shop.Screenshot("6-order-completed");

        await marty.OpensOrders();

        await Expect(shop.Page).ToHaveURLAsync(new Regex($".*/shop/customers/{marty.CustomerId}/orders"));
        await shop.ExpectPageShowing("Marty McFly", "Completed");
        shop.ExpectNoFailedResponses();
        await shop.Screenshot("7-orders");
    }

    [Fact]
    public async Task OpeningOrderIdsPanel_CopiesOrderId()
    {
        await marty.LogsIn();
        await marty.AddsToCart(0);
        await marty.ChecksOut();
        await marty.OpensTheIdsOfTheOrder();
        await marty.WaitsForTheOrderPageToRefresh();
        await shop.Screenshot("20-order-ids");

        await marty.Copies("order");

        var orderId = $"urn:ecommerce:order:{marty.OrderTail}";
        await Expect(shop.Page.GetByText(orderId)).ToBeVisibleAsync();
        (await shop.Page.EvaluateAsync<string>("navigator.clipboard.readText()")).ShouldBe(orderId);
        await Expect(shop.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Copy the order id" }))
            .ToHaveAttributeAsync("data-copied", "");
        shop.ExpectNoFailedResponses();
    }

    [Fact]
    public async Task OpeningScalarWebApi_ShowsEachModuleDocument()
    {
        await shop.Page.GotoAsync(shop.Url("/orders/scalar/"));

        await shop.ExpectPageShowing("The customer's orders: their status, canceling");
        shop.ExpectNoFailedResponses();
        await shop.Screenshot("8-scalar-web-api", fullPage: false);
    }

    [Fact]
    public async Task OpeningScalarMessages_ShowsEachModuleChannelsAndMessages()
    {
        await shop.Page.GotoAsync(shop.Url("/orders/scalar/"));
        await shop.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "orders: web API", Exact = true })
            .ClickAsync();

        await shop.Page.GetByRole(AriaRole.Option, new PageGetByRoleOptions { Name = "orders: messages", Exact = true })
            .ClickAsync();

        await shop.ExpectPageShowing("OrderSaga reacts to the checkout, the payment and the shipment");
        shop.ExpectNoFailedResponses();
        await shop.Screenshot("9-scalar-messages", fullPage: false);
    }

    public ValueTask DisposeAsync() => shop.DisposeAsync();
}
