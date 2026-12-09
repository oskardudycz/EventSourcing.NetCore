using System.Text.RegularExpressions;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace ECommerce.Tests.Shop;

public class ShopTelemetryInBrowserTests: IClassFixture<Chromium>, IAsyncLifetime
{
    private const string GrafanaNotSetUp = "Grafana not set up yet";

    private readonly ShopInBrowser shop;
    private readonly Customer customer;
    private readonly WarehouseKeeper warehouse;

    public ShopTelemetryInBrowserTests(ECommerceApps apps, Chromium chromium)
    {
        shop = new ShopInBrowser(apps, chromium);
        customer = new Customer(shop);
        warehouse = new WarehouseKeeper(shop);
    }

    public ValueTask InitializeAsync() => new(shop.Open());

    [Fact(Skip = GrafanaNotSetUp)]
    public async Task CheckingOutShowsTheOrderAwaitingPaymentOnceTheSagaPlacedIt()
    {
        await CartWithTwoProducts();

        await customer.ChecksOut();

        await Expect(shop.Page).ToHaveURLAsync(new Regex(".*" + Regex.Escape(customer.Order)));
        await shop.ExpectPageShowing("Awaiting payment", "Pay now");
        shop.ExpectNoFailedResponses();
    }

    [Fact(Skip = GrafanaNotSetUp)]
    public async Task PayingReturnsToTheOrderWhichWaitsForTheWarehouseToSendThePackage()
    {
        await PaymentPage();

        await customer.PaysWithACardThatWorks();

        await shop.ExpectPageShowing("Processing");
        await shop.ExpectPageNotShowing("Pay now");
        shop.ExpectNoFailedResponses();
    }

    [Fact(Skip = GrafanaNotSetUp)]
    public async Task TheWarehouseSendingThePackageCompletesTheOrderOnTheCustomersPageInPlace()
    {
        await PaidOrder();
        await shop.MarkThePage();

        await warehouse.SendsThePackageOf(customer);

        await shop.ExpectPageShowing("Completed", "Sandbox Express");
        await shop.ExpectPageNotShowing("Pay now");
        await shop.ExpectUpdatedInPlace();
        shop.ExpectNoFailedResponses();
    }

    [Fact(Skip = GrafanaNotSetUp)]
    public async Task TheWarehouseRejectingThePackageCancelsTheOrder()
    {
        await PaidOrder();

        await warehouse.RejectsThePackageOf(customer);

        await shop.ExpectPageShowing("Canceled");
        shop.ExpectNoFailedResponses();
    }

    [Fact(Skip = GrafanaNotSetUp)]
    public async Task TheSoldOutProductLeavesTheOrderOutOfStockWithOnlyTheWayToCancelIt()
    {
        await customer.LogsIn();
        await customer.AddsToCart(4);

        await customer.ChecksOut();

        await shop.ExpectPageShowing("Out of stock", "Cancel order");
        await shop.ExpectPageNotShowing("Pay now");
        shop.ExpectNoFailedResponses();
    }

    [Fact(Skip = GrafanaNotSetUp)]
    public async Task TheOrdersPageListsTheCompletedOrder()
    {
        await PaidOrder();
        await warehouse.SendsThePackageOf(customer);
        await customer.WaitsUntilTheOrderIs("Completed");

        await customer.OpensOrders();

        await Expect(shop.Page).ToHaveURLAsync(new Regex($".*/shop/customers/{customer.CustomerId}/orders"));
        await shop.ExpectPageShowing("Completed");
    }

    [Fact(Skip = GrafanaNotSetUp)]
    public async Task APurchaseReachesGrafanaAsOneTraceAsMetricsAndAsLogs()
    {
        await PaidOrder();

        await warehouse.SendsThePackageOf(customer);

        await shop.ExpectPageShowing("Completed");
        throw new NotImplementedException("The trace, metrics and logs in Grafana are checked once Grafana is set up");
    }

    public ValueTask DisposeAsync() => shop.DisposeAsync();

    private async Task CartWithTwoProducts()
    {
        await customer.LogsIn();
        await customer.AddsToCart(0);
        await customer.AddsToCart(1);
    }

    private async Task PaymentPage()
    {
        await CartWithTwoProducts();
        await customer.ChecksOut();
        await customer.PaysNow();
    }

    private async Task PaidOrder()
    {
        await PaymentPage();
        await customer.PaysWithACardThatWorks();
    }
}
