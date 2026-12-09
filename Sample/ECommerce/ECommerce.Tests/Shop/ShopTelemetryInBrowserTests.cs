using System.Text.RegularExpressions;
using ECommerce.Tests.Grafana;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace ECommerce.Tests.Shop;

public class ShopTelemetryInBrowserTests: IClassFixture<Chromium>, IAsyncLifetime
{
    private readonly ECommerceApps apps;
    private readonly ShopInBrowser shop;
    private readonly Customer customer;
    private readonly WarehouseKeeper warehouse;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    public ShopTelemetryInBrowserTests(ECommerceApps apps, Chromium chromium)
    {
        this.apps = apps;
        shop = new ShopInBrowser(apps, chromium);
        customer = new Customer(shop);
        warehouse = new WarehouseKeeper(shop);
    }

    public ValueTask InitializeAsync() => new(shop.Open());

    [Fact]
    public async Task CheckingOutShowsTheOrderAwaitingPaymentOnceTheSagaPlacedIt()
    {
        await CartWithTwoProducts();

        await customer.ChecksOut();

        await Expect(shop.Page).ToHaveURLAsync(new Regex(".*" + Regex.Escape(customer.Order)));
        await shop.ExpectPageShowing("Awaiting payment", "Pay now");
        shop.ExpectNoFailedResponses();
    }

    [Fact]
    public async Task PayingReturnsToTheOrderWhichWaitsForTheWarehouseToSendThePackage()
    {
        await PaymentPage();

        await customer.PaysWithACardThatWorks();

        await shop.ExpectPageShowing("Processing");
        await shop.ExpectPageNotShowing("Pay now");
        shop.ExpectNoFailedResponses();
    }

    [Fact]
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

    [Fact]
    public async Task TheWarehouseRejectingThePackageCancelsTheOrder()
    {
        await PaidOrder();

        await warehouse.RejectsThePackageOf(customer);

        await shop.ExpectPageShowing("Canceled");
        shop.ExpectNoFailedResponses();
    }

    [Fact]
    public async Task TheSoldOutProductLeavesTheOrderOutOfStockWithOnlyTheWayToCancelIt()
    {
        await customer.LogsIn();
        await customer.AddsToCart(4);

        await customer.ChecksOut();

        await shop.ExpectPageShowing("Out of stock", "Cancel order");
        await shop.ExpectPageNotShowing("Pay now");
        shop.ExpectNoFailedResponses();
    }

    [Fact]
    public async Task TheOrdersPageListsTheCompletedOrder()
    {
        await PaidOrder();
        await warehouse.SendsThePackageOf(customer);
        await customer.WaitsUntilTheOrderIs("Completed");

        await customer.OpensOrders();

        await Expect(shop.Page).ToHaveURLAsync(new Regex($".*/shop/customers/{customer.CustomerId}/orders"));
        await shop.ExpectPageShowing("Completed");
    }

    [Fact]
    public async Task APurchaseReachesGrafanaAsOneTraceAsMetricsAndAsLogs()
    {
        await PaidOrder();

        await warehouse.SendsThePackageOf(customer);

        await shop.ExpectPageShowing("Completed");
        GrafanaApi.Flushed(apps.Carts.Services, apps.Orders.Services, apps.Payments.Services, apps.Shipments.Services);
        await apps.Grafana.ExpectTraceInTempo(
            GrafanaApi.TraceWith(new Dictionary<string, string>
            {
                ["eventdriven.command.type"] = "PlaceOrder",
                ["eventdriven.stream.name"] = "Order-" + customer.OrderTail
            }),
            new TempoSpan(
                "POST shop/customers/{customerId:guid}/cart/checkout",
                new TempoSpan(
                    "handle ShoppingCartCheckedOut",
                    new TempoSpan("handle PlaceOrder", new TempoSpan("command.handle")))),
            ct);
        await apps.Grafana.ExpectCommandsHandled("PlaceOrder", ct);
        await apps.Grafana.ExpectEventsAppended("OrderCompleted", ct);
        await apps.Grafana.ExpectLogsOf("Orders.Api", ct);
        await apps.Grafana.ExpectLogsInLoki(
            $"{{service_name=\"Orders.Api\"}} | customerId=\"{customer.CustomerId}\"", ct);
        await apps.Grafana.ExpectMetricInPrometheus(
            "increase(ecommerce_order_lead_time_milliseconds_count{ecommerce_order_stage=\"completed\"}[5m])", ct);
        await apps.Grafana.ExpectMetricInPrometheus("sum(eventdriven_processor_handle_milliseconds_count)", ct);
        await apps.Grafana.ExpectMetricInPrometheus("sum(eventdriven_subscription_lag_milliseconds_count)", ct);
        await apps.Grafana.ExpectMetricInPrometheus("max(eventdriven_subscription_lag_max_milliseconds)", ct);
        await apps.Grafana.ScreenshotOf(shop.Page, "purchases", ShopInBrowser.ScreenshotPath("13-grafana-purchases"));
        await apps.Grafana.ScreenshotOf(shop.Page, "eventdriven-internals",
            ShopInBrowser.ScreenshotPath("14-grafana-commands-and-event-store"));
        await apps.Grafana.ScreenshotOf(shop.Page, "purchase-flow", ShopInBrowser.ScreenshotPath("15-grafana-purchase-flow"));
        await apps.Grafana.ScreenshotOfRow(shop.Page, "purchases", "Business", "Order lead time",
            ShopInBrowser.ScreenshotPath("18-grafana-business"));
        await apps.Grafana.ScreenshotOfAlertRules(shop.Page, "E-Commerce", "Capture failed",
            ShopInBrowser.ScreenshotPath("19-grafana-alert-rules"));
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
