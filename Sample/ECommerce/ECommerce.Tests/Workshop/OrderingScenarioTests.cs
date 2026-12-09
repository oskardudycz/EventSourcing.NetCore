using Ogooreck.API;
using Shouldly;
using Xunit;
using static ECommerce.Tests.Purchase.OrderRequests;
using static ECommerce.Tests.Purchase.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;
using ShoppingCartRequests = ECommerce.Tests.Purchase.ShoppingCartRequests;

namespace ECommerce.Tests.Workshop;

public class OrderingScenarioTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Gaby = Customer("ordering", "Gaby");
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Hugo = Customer("ordering", "Hugo");
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Ivy = Customer("ordering", "Ivy");
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Igor = Customer("ordering", "Igor");

    private TestStep WorkshopRuns => TheWorkshopRuns("ordering");

    [Fact]
    public async Task GabysPayment_IsRecordedWhileHerStockReservationIsStillDelayed()
    {
        var gabysPurchase = await PurchaseOf(Gaby);

        await Payments.Given([WorkshopRuns, .. CheckedOut(gabysPurchase), On(Orders, PayNow(gabysPurchase)),
                TheMessageIsDelayed()])
            .When(PayOnTheCheckoutPage(gabysPurchase.PaymentId))
            .Then([], Ct);

        var order = TypesOf(await StreamOf(gabysPurchase.OrderStream));
        order.ShouldContain("OrderPaymentAuthorized");
        order.ShouldNotContain("OrderStockReserved");
    }

    [Fact]
    public async Task GabysOrder_IsConfirmedOnceTheDelayedStockReservationArrives()
    {
        var gabysPurchase = await PurchaseOf(Gaby);

        await Orders.Given([
                WorkshopRuns, .. CheckedOut(gabysPurchase), On(Orders, PayNow(gabysPurchase)), TheMessageIsDelayed(),
                On(Payments, PayOnTheCheckoutPage(gabysPurchase.PaymentId)), Time.Passes(Timings.StockReservedDelay)
            ])
            .When(TheDelayedMessagesAreSent())
            .Then([], Ct);

        var order = TypesOf(await StreamOf(gabysPurchase.OrderStream));
        order.ShouldBeInOrder("OrderPaymentAuthorized", "OrderStockReserved", "OrderConfirmed");
        order.Count(type => type == "OrderConfirmed").ShouldBe(1);
        Handling(gabysPurchase, "PaymentAuthorized", "orders-payments-responses").StartTimeUtc
            .ShouldBeLessThan(Handling(gabysPurchase, "StockReserved", "orders-shipments-responses").StartTimeUtc);
    }

    [Fact]
    public async Task HugosCancelThenPay_EndsWithTheHoldReleased()
    {
        var hugosPurchase = await PurchaseOf(Hugo);

        await Payments.Given([
                WorkshopRuns, .. WaitingForThePayment(hugosPurchase),
                On(Orders, CancelOrder(hugosPurchase.CustomerId, hugosPurchase.OrderId))
            ])
            .When(PayOnTheCheckoutPage(hugosPurchase.PaymentId))
            .Then([
                ExpectMetric("eventdriven.event.appending.count",
                    new Dictionary<string, string> { ["eventdriven.event.type"] = "OrderClosedUnpaid" }, 0),
                ExpectMetric("eventdriven.event.appending.count",
                    new Dictionary<string, string> { ["eventdriven.event.type"] = "PaymentAuthorizationExpired" }, 0)
            ], Ct);

        var order = await StreamOf(hugosPurchase.OrderStream);
        TypesOf(order).ShouldBeInOrder("OrderCanceled", "OrderPaymentReleaseRequested");
        Field(DataOf(order, "OrderCanceled"), "paymentStatus").ShouldBe("NotAuthorized");
        TypesOf(await StreamOf(hugosPurchase.PaymentStream)).ShouldBeInOrder("PaymentAuthorized", "PaymentCanceled");
        SpanNamed(hugosPurchase, "handle RecordOrderPaymentAuthorization").StartTimeUtc
            .ShouldBeLessThanOrEqualTo(SpanNamed(hugosPurchase, "handle CancelPayment").StartTimeUtc);
    }

    [Fact]
    public async Task IvysLateReservation_IsReleased()
    {
        var ivysPurchase = await PurchaseOf(Ivy);

        await Orders.Given([
                WorkshopRuns, .. CheckedOut(ivysPurchase),
                On(Orders, CancelOrder(ivysPurchase.CustomerId, ivysPurchase.OrderId)), TheMessageIsDelayed(),
                Time.Passes(Timings.StockReservedDelay)
            ])
            .When(TheDelayedMessagesAreSent())
            .Then([], Ct);

        var order = await StreamOf(ivysPurchase.OrderStream);
        TypesOf(order).ShouldBeInOrder("OrderCanceled", "OrderStockReleaseRequested");
        Field(DataOf(order, "OrderCanceled"), "shipmentStatus").ShouldBe("NotReserved");
        TypesOf(await StreamOf(ivysPurchase.ShipmentStream)).ShouldBe(["StockReserved", "StockReleased"]);
        SpanNamed(ivysPurchase, "handle RecordOrderStockReservation").StartTimeUtc
            .ShouldBeLessThanOrEqualTo(SpanNamed(ivysPurchase, "handle ReleaseStock").StartTimeUtc);
    }

    [Fact]
    public async Task TheStreamPositionOfACart_HasNoGaps()
    {
        var purchase = AnotherCustomersPurchase();

        await Carts.Given(CartChangedBetweenAnotherCustomersChanges(purchase))
            .When(ShoppingCartRequests.CheckOut(purchase.CustomerId, WeakETag(3)))
            .Then([], Ct);

        var positions = (await StreamOf(purchase.CartStream)).Select(@event => @event.Version).ToList();
        for (var position = 1; position < positions.Count; position++)
            positions[position].ShouldBe(positions[position - 1] + 1);
    }

    [Fact]
    public async Task TheGlobalPositionOfACart_HasGapsWhereOtherStreamsWrote()
    {
        var purchase = AnotherCustomersPurchase();

        await Carts.Given(CartChangedBetweenAnotherCustomersChanges(purchase))
            .When(ShoppingCartRequests.CheckOut(purchase.CustomerId, WeakETag(3)))
            .Then([], Ct);

        var positions = (await StreamOf(purchase.CartStream)).Select(@event => @event.SeqId).ToList();
        (positions[^1] - positions[0]).ShouldBeGreaterThan(positions.Count - 1L);
    }

    [Fact]
    public async Task EverySubscription_StoresItsPosition()
    {
        var purchase = AnotherCustomersPurchase();

        await Carts.Given([WorkshopRuns, .. Cart(purchase)])
            .When(CheckOut(purchase))
            .Then([], Ct);

        foreach (var schema in Schemas)
            (await Stored($"select name from {schema}.mt_event_progression where last_seq_id is null"))
                .ShouldBeEmpty();
    }

    [Fact]
    public async Task RolledBackAppends_LeaveGapsInTheGlobalPositionButNoneInAnyStream()
    {
        var purchase = AnotherCustomersPurchase();

        await Payments.Given([WorkshopRuns, .. WaitingForThePayment(purchase), Time.Passes(TimeSpan.FromMinutes(3))])
            .When(PayOnTheCheckoutPage(purchase.PaymentId))
            .Then([], Ct);

        foreach (var schema in Schemas)
        {
            var positions = (await Stored(
                    $"select count(*) as events, max(seq_id) - min(seq_id) + 1 as span from {schema}.mt_events"))
                .Single();
            ((long)positions["span"]!).ShouldBeGreaterThanOrEqualTo((long)positions["events"]! + 3, schema);
            (await Stored($"""
                           select stream_id from {schema}.mt_events group by stream_id
                           having max(version) <> count(*) or min(version) <> 1
                           """)).ShouldBeEmpty(schema);
        }
    }

    [Fact]
    public async Task TheCart_SendsOneSummaryEventForItsChanges()
    {
        var purchase = AnotherCustomersPurchase();

        await Carts.Given(CartChangedBetweenAnotherCustomersChanges(purchase))
            .When(ShoppingCartRequests.CheckOut(purchase.CustomerId, WeakETag(3)))
            .Then([], Ct);

        TypesOf(await StreamOf(purchase.CartStream)).ShouldBe([
            "ProductItemAddedToShoppingCart", "ProductItemAddedToShoppingCart", "ProductItemRemovedFromShoppingCart",
            "ShoppingCartCheckedOut"
        ]);
        Header(RecordsAbout("shopping_carts-external", purchase.CartId.Value).ShouldHaveSingleItem(), "__TypeId__")
            .ShouldEndWith("shopping_cart_checked_out:v1");
    }

    [Fact]
    public async Task IgorsSend_IsHeldAndTheMessagesBehindItWait()
    {
        var igorsPurchase = await PurchaseOf(Igor);
        var anotherPurchase = AnotherCustomersPurchase();

        await Shipments.Given([
                WorkshopRuns, .. Paid(igorsPurchase), .. Paid(anotherPurchase), SendPackage(igorsPurchase),
                DeliverPackage(igorsPurchase), TheHandlerIsHeld()
            ])
            .When(Attempt(SendPackage(anotherPurchase)))
            .Then([], Ct);

        TypesOf(await StreamOf(igorsPurchase.ShipmentStream)).ShouldNotContain("PackageWasSent");
        TypesOf(await StreamOf(anotherPurchase.ShipmentStream)).ShouldNotContain("PackageWasSent");
    }

    [Fact]
    public async Task IgorsDelivery_IsHandledAfterTheSlowSendAndBeforeTheMessagesBehindIt()
    {
        var igorsPurchase = await PurchaseOf(Igor);
        var anotherPurchase = AnotherCustomersPurchase();

        await Shipments.Given([
                WorkshopRuns, .. Paid(igorsPurchase), .. Paid(anotherPurchase), SendPackage(igorsPurchase),
                DeliverPackage(igorsPurchase), SendPackage(anotherPurchase), TheHandlerIsHeld()
            ])
            .When(Time.Passes(Timings.SlowSend))
            .Then([], Ct);

        var igors = await StreamOf(igorsPurchase.ShipmentStream);
        var others = await StreamOf(anotherPurchase.ShipmentStream);
        TypesOf(igors).TakeLast(2).ShouldBe(["PackageWasSent", "PackageWasDelivered"]);
        TypesOf(others).ShouldContain("PackageWasSent");
        igors.First(@event => @event.Type == "PackageWasSent").SeqId
            .ShouldBeLessThan(others.First(@event => @event.Type == "PackageWasSent").SeqId);
    }

    [Fact]
    public async Task TwoConsumers_KeepAKeyOnOnePartition()
    {
        var purchase = AnotherCustomersPurchase();

        await Shipments.Given([WorkshopRuns, SwitchTwoConsumersPerQueue(true), .. Completed(purchase)])
            .When(DeliverPackage(purchase))
            .Then([], Ct);

        TypesOf(await StreamOf(purchase.OrderStream)).ShouldContain("OrderConfirmed");
        var partitionsOfEachKey = RecordsAbout("shipments-internal", purchase.ShipmentId.Value)
            .GroupBy(record => record.Message.Key)
            .Select(key => key.Select(record => record.Partition.Value).Distinct().Count())
            .ToList();
        partitionsOfEachKey.ShouldNotBeEmpty();
        partitionsOfEachKey.ShouldAllBe(partitions => partitions == 1);
    }

    [Fact]
    public async Task IgorsDelivery_KeepsItsPartitionWithTwoConsumers()
    {
        var igorsPurchase = await PurchaseOf(Igor);

        await Shipments.Given([
                WorkshopRuns, SwitchTwoConsumersPerQueue(true), .. Paid(igorsPurchase), SendPackage(igorsPurchase),
                DeliverPackage(igorsPurchase), TheHandlerIsHeld()
            ])
            .When(Time.Passes(Timings.SlowSend))
            .Then([], Ct);

        TypesOf(await StreamOf(igorsPurchase.ShipmentStream)).TakeLast(2)
            .ShouldBe(["PackageWasSent", "PackageWasDelivered"]);
        var records = RecordsAbout("shipments-internal", igorsPurchase.ShipmentId.Value);
        records.Count.ShouldBeGreaterThanOrEqualTo(2);
        records.Select(record => record.Partition.Value).Distinct().Count().ShouldBe(1);
        records.Select(record => record.Message.Key).Distinct().Count().ShouldBe(1);
    }

    private TestStep[] CartChangedBetweenAnotherCustomersChanges(Purchase purchase)
    {
        var neighbour = AnotherCustomersPurchase();
        var shoes = Guid.NewGuid();
        var shirt = Guid.NewGuid();

        return
        [
            WorkshopRuns,
            AddProductItem(purchase.CustomerId, shoes, 1),
            AddProductItem(neighbour.CustomerId, shoes, 1),
            AddProductItem(purchase.CustomerId, shirt, 1),
            AddProductItem(neighbour.CustomerId, shirt, 1),
            Delete($"/customers/{purchase.CustomerId}/shopping-carts/current/product-items",
                new RequestOptions
                {
                    Query = new { productId = shoes, quantity = 1 }, Headers = [("If-Match", WeakETag(2))]
                })
        ];
    }

    private TestStep TheMessageIsDelayed() =>
        Action(context => FaultyBusOf(Shipments.Services).WhenDelayedMessages(1, context.CancellationToken));

    private TestStep TheDelayedMessagesAreSent() =>
        Action(context => FaultyBusOf(Shipments.Services).WhenDelayedMessagesSent(context.CancellationToken));

    private TestStep TheHandlerIsHeld() =>
        Action(context => FaultyBusOf(Shipments.Services).WhenHeldHandlers(1, context.CancellationToken));
}

public static class OrderAssertions
{
    public static void ShouldBeInOrder(this IReadOnlyList<string> types, params string[] subsequence)
    {
        var position = 0;
        foreach (var type in types)
            if (position < subsequence.Length && type == subsequence[position])
                position++;

        position.ShouldBe(subsequence.Length,
            $"{string.Join(", ", types)} should contain {string.Join(", ", subsequence)} in this order");
    }
}
