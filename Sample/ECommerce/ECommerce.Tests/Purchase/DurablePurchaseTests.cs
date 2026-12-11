using Core.Messaging.Faults;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static Core.Marten.Subscriptions.Faults.SubscriptionFaults;
using static ECommerce.Tests.Purchase.OrderRequests;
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
        await carts.Given(cartWithShoes)
            .When(CheckOut(customerId, WeakETag(1)))
            .Then([ExpectMetric("ecommerce.orders.in.progress", new Dictionary<string, string>(), 1)], ct);

        await shipments.Given(
                On(orders, PayNow(customerId, orderId, paymentId)),
                On(payments, ProviderConfirms(paymentId)),
                On(payments, ProviderRefusesEverythingAfterAuthorizing(paymentId)))
            .When(WarehouseSendsThePackage(shipmentId))
            .Then([ExpectMetric("ecommerce.orders.awaiting.payment", new Dictionary<string, string>(), 1)], ct);

        var progress = await orders.Services.GetRequiredService<IDocumentStore>().Advanced
            .AllProjectionProgress(token: ct);
        progress.ShouldNotContain(shard => shard.ShardName.StartsWith("order-metrics", StringComparison.Ordinal));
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
}
