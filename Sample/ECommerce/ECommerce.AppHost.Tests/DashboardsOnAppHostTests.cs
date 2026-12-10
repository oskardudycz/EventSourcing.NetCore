using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.AppHost.SandboxRequests;
using static ECommerce.Tests.Purchase.OrderRequests;
using static ECommerce.Tests.Purchase.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;
using CartMessages = Carts.Messaging;
using OrderMessages = Orders.Messaging;
using PaymentMessages = Payments.Messaging;
using ShipmentMessages = Shipments.Messaging;

namespace ECommerce.Tests.AppHost;

public abstract class DashboardsOnAppHostTests(ECommerceAppHost appHost)
{
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheDashboardsShowACompletedPurchase()
    {
        var customerId = Guid.NewGuid();
        var orderId = OrderMessages.OrderId.DerivedFrom(CartMessages.ShoppingCartId.Of(customerId, 1).Value);
        var paymentId = PaymentMessages.PaymentId.DerivedFrom(orderId.Value);
        var shipmentId = ShipmentMessages.ShipmentId.DerivedFrom(orderId.Value);

        await appHost.Gateway.Given(
                AddProductItem(customerId, Guid.NewGuid(), 2),
                CheckOut(customerId, WeakETag(1)),
                PayNow(customerId, orderId, paymentId),
                PaysOnTheSandboxCheckout(customerId, orderId, paymentId),
                WarehouseSendsThePackageOnTheSandboxPage(shipmentId))
            .When(Eventually(GetOrderStatus(customerId, orderId)))
            .Then([ExpectResponse(OK, Body(new { progress = "Completed" }))], ct);

        new[] { "Commands and event store", "Purchase flow", "Purchases" }
            .ShouldBeSubsetOf(await appHost.Grafana.DashboardTitles(ct));
        await appHost.Grafana.ExpectValidDashboardQueries(ct);
        await appHost.Grafana.ExpectDashboardShowing("eventdriven-internals",
        [
            "Commands handled", "Success rate", "p95 command latency", "Events appended",
            "Commands by type and status", "Command latency", "Events appended by type",
            "Reads and appends by status", "Read and append latency", "HTTP requests", "HTTP latency",
            "Subscription lag"
        ], ct);
        await appHost.Grafana.ExpectEachQueryShowing("eventdriven-internals", "Subscription lag", ct);
        await appHost.Grafana.ExpectDashboardShowing("purchases",
        [
            "Orders placed", "Orders completed", "Orders by outcome", "Payments", "Shipments",
            "Subscription lag", "Checkout to order", "Paid orders", "Revenue", "Average order value",
            "Order lead time"
        ], ct);
        await appHost.Grafana.ExpectDashboardShowing("purchase-flow",
            ["Messages published per channel", "Messages handled per channel", "HTTP requests"], ct);
    }
}

[Trait("Category", "SkipCI")]
[Collection(ShopWithGrafanaOnKafkaCollection.Name)]
public class DashboardsOnAppHostWithKafkaTests(ShopWithGrafanaOnKafka appHost): DashboardsOnAppHostTests(appHost);

[Trait("Category", "SkipCI")]
[Collection(ShopWithGrafanaOnRabbitMQCollection.Name)]
public class DashboardsOnAppHostWithRabbitMQTests(ShopWithGrafanaOnRabbitMQ appHost): DashboardsOnAppHostTests(appHost);
