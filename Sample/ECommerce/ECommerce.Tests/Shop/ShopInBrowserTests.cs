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
    public async Task ACustomerLogsInBuysTwoProductsAndPaysOnTheSandboxPage()
    {
        await marty.TypesTheirName();
        await marty.PressesLogIn();
        await marty.AddsToCart(0);
        await marty.AddsToCart(1);
        await marty.ChecksOut();
        await marty.PaysNow();
        await marty.TypesTheTestCard();
        await marty.Pays();
        await warehouse.SendsThePackageOf(marty);
        await marty.WaitsUntilTheOrderIs("Completed");

        await marty.OpensOrders();

        await Expect(shop.Page).ToHaveURLAsync(new Regex($".*/shop/customers/{marty.CustomerId}/orders"));
        await shop.ExpectPageShowing("Marty McFly", "Completed");
        shop.ExpectNoFailedResponses();
    }

    [Fact]
    public async Task ACustomerOpensTheIdsOfTheirOrderAndCopiesTheOrderId()
    {
        await marty.LogsIn();
        await marty.AddsToCart(0);
        await marty.ChecksOut();
        await marty.OpensTheIdsOfTheOrder();
        await marty.WaitsForTheOrderPageToRefresh();

        await marty.Copies("order");

        var orderId = $"urn:ecommerce:order:{marty.OrderTail}";
        await Expect(shop.Page.GetByText(orderId)).ToBeVisibleAsync();
        (await shop.Page.EvaluateAsync<string>("navigator.clipboard.readText()")).ShouldBe(orderId);
        await Expect(shop.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Copy the order id" }))
            .ToHaveAttributeAsync("data-copied", "");
        shop.ExpectNoFailedResponses();
    }

    public ValueTask DisposeAsync() => shop.DisposeAsync();
}
