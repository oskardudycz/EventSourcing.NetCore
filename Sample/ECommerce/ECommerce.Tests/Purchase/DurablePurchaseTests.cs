using System.Diagnostics.Metrics;
using Core.OpenTelemetry;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static Core.Marten.Subscriptions.Faults.SubscriptionFaults;
using static ECommerce.Tests.Purchase.PaymentRequests;
using static ECommerce.Tests.Purchase.ShipmentRequests;
using static Ogooreck.API.ApiSpecification;
using OrderFacade = Orders.Messaging.OrderFacade;
using OrderPaymentCaptured = Orders.Messaging.OrderEvent.OrderPaymentCaptured;

namespace ECommerce.Tests.Purchase;

public abstract class DurablePurchaseTests(ShopApps shop): PurchaseTests(shop)
{
    [Fact]
    public async Task ASubscriptionFailingOnceAfterTheCaptureStillCountsTheRevenueOnce()
    {
        await shipments.Given(Scenario(paidOrder, EverySubscriptionFailsOnceAfterHandlingTheCapture(), MessagesFromHere()))
            .When(WarehouseSendsThePackage(shipmentId))
            .Then([ExpectMetric("ecommerce.order.revenue", new Dictionary<string, string>(), 1)], ct);

        ExpectSentSinceTheMarker(new OrderPaymentCaptured(orderId, paymentId.Value, totalPrice, now));
        var handling = shop.SubscriptionFaults.SubscriptionsHandling(typeof(OrderPaymentCaptured));
        handling.ShouldNotBeEmpty();
        handling.ShouldAllBe(subscription => shop.SubscriptionFaults.DeliveriesOf(
            subscription, OrderFacade.MapToStreamId(orderId), typeof(OrderPaymentCaptured)) == 2);
    }

    [Fact]
    public async Task ThereIsNoOrderMetricsSubscription()
    {
        await shipments.Given(Scenario(paidOrder, On(payments, ProviderRefusesEverythingAfterAuthorizing(paymentId))))
            .When(WarehouseSendsThePackage(shipmentId))
            .Then([], ct);

        var progress = await orders.Services.GetRequiredService<IDocumentStore>().Advanced
            .AllProjectionProgress(token: ct);
        progress.ShouldNotContain(shard => shard.ShardName.StartsWith("order-metrics", StringComparison.Ordinal));
        OrdersGauge("ecommerce.orders.in.progress").ShouldHaveSingleItem().ShouldBeGreaterThan(0);
        OrdersGauge("ecommerce.orders.awaiting.payment").ShouldHaveSingleItem().ShouldBeGreaterThan(0);
    }

    private TestStep EverySubscriptionFailsOnceAfterHandlingTheCapture() =>
        Action(_ =>
        {
            shop.SubscriptionFaults.SwitchOn(new FailOnceAfterHandling(
                EventMatch.InEverySubscription(typeof(OrderPaymentCaptured), customerId.ToString())));
            return Task.CompletedTask;
        });

    private List<double> OrdersGauge(string name)
    {
        var ordersMeter = orders.Services.GetRequiredService<IMeterFactory>().Create(ActivitySourceProvider.DefaultSourceName);
        var values = new List<double>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter == ordersMeter && instrument.Name == name)
                meterListener.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, value, _, _) => values.Add(value));
        listener.Start();
        listener.RecordObservableInstruments();

        values.ShouldNotBeEmpty($"Gauge {name}");
        return values;
    }
}
