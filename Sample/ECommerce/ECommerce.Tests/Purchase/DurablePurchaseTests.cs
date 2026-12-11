using System.Diagnostics.Metrics;
using Core.Messaging.Faults;
using Core.OpenTelemetry;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static Core.Marten.Subscriptions.Faults.SubscriptionFaults;
using static ECommerce.Tests.Purchase.PaymentRequests;
using static ECommerce.Tests.Purchase.ShipmentRequests;
using static ECommerce.Tests.Purchase.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;
using CartMessages = Carts.Messaging;
using OrderCompleted = Orders.Messaging.OrderEvent.OrderCompleted;
using OrderFacade = Orders.Messaging.OrderFacade;
using OrderMessages = Orders.Messaging;
using OrderPackageSent = Orders.Messaging.OrderEvent.OrderPackageSent;
using OrderPaymentCaptured = Orders.Messaging.OrderEvent.OrderPaymentCaptured;
using OrderPaymentDue = Orders.Messaging.OrderEvent.OrderPaymentDue;
using ShipmentMessages = Shipments.Messaging;

namespace ECommerce.Tests.Purchase;

public abstract class DurablePurchaseTests(ShopApps shop): PurchaseTests(shop)
{
    [Fact]
    public async Task ASubscriptionFailingOnceAfterTheCaptureStillCountsTheRevenueOnce()
    {
        await shipments.Given(Scenario(paidOrder, EverySubscriptionFailsOnceAfterHandlingTheCapture()))
            .When(WarehouseSendsThePackage(shipmentId))
            .Then([
                ExpectAppendedIn(orders.Appended,
                    new OrderPackageSent(orderId, Carrier, TrackingNumber, now),
                    new OrderPaymentDue(orderId, paymentId.Value, now),
                    new OrderPaymentCaptured(orderId, paymentId.Value, totalPrice, now),
                    new OrderCompleted(orderId, now)),
                ExpectMetric("ecommerce.order.revenue", new Dictionary<string, string>(), 1)
            ], ct);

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

    [Fact]
    public Task ACheckoutWhileTheBrokerIsUnreachable_PlacesTheOrderOnceTheBrokerIsBack() =>
        carts.Given(Scenario(cartWithShoes, TheBrokerIsUnreachableUntilItRefusesTheCheckout()))
            .When(CheckOut(customerId, WeakETag(1)))
            .Then([
                ExpectPublished(
                    CartCheckedOut(),
                    PlaceOrder(),
                    new OrderMessages.AuthorizePayment(paymentId.Value, orderId.Value, totalPrice, null, null),
                    new OrderMessages.ReserveStock(orderId.Value, orderedShipmentItems, null, null),
                    new ShipmentMessages.StockReserved(shipmentId.Value, orderId.Value, now),
                    new OrderMessages.RecordOrderStockReservation(orderId.Value, shipmentId.Value, now))
            ], ct);

    private TestStep TheBrokerIsUnreachableUntilItRefusesTheCheckout() =>
        Action(step =>
        {
            var outage = new MessageFaults.FailEveryPublish(
                MessageFaults.MessageMatch.Of(typeof(CartMessages.ShoppingCartCheckedOut), customerId.ToString()),
                TimeSpan.FromMinutes(2));
            shop.Faults.SwitchOn(outage);
            _ = carts.Services.GetRequiredService<FaultyMessageBus>().WhenRefusedPublishes(1, ct)
                .ContinueWith(_ => shop.Faults.SwitchOff(outage), TaskScheduler.Default);
            return Task.CompletedTask;
        });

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
