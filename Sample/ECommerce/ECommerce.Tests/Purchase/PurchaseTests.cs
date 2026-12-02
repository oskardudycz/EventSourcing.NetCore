using System.Globalization;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Purchase.OrderRequests;
using static ECommerce.Tests.Purchase.PaymentRequests;
using static ECommerce.Tests.Purchase.ShipmentRequests;
using static ECommerce.Tests.Purchase.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;
using CartMessages = Carts.Messaging;
using OrderItems = Orders.CustomerOrders;
using OrderMessages = Orders.Messaging;
using PaymentMessages = Payments.Messaging;
using ShipmentMessages = Shipments.Messaging;

namespace ECommerce.Tests.Purchase;

public class PurchaseTests
{
    private const string NotImplemented = "Not implemented: purchase";
    private const string NeedsOgooreckCheck = "Not implemented: purchase; needs an Ogooreck check that it cannot make yet";
    private const double UnitPrice = 100;
    private static readonly TimeSpan PaymentValidity = TimeSpan.FromHours(24);
    private static readonly TimeSpan TimeToPay = TimeSpan.FromDays(7);
    private static readonly TimeSpan AuthorizationValidity = TimeSpan.FromDays(7);

    private readonly CartsApi carts;
    private readonly OrdersApi orders;
    private readonly PaymentsApi payments;
    private readonly ShipmentsApi shipments;
    private readonly Time time = new();
    private readonly PaymentMessages.SandboxPaymentGateway paymentGateway = new();
    private readonly ShipmentMessages.SandboxWarehouse warehouse = new();
    private readonly MessageFaults messageFaults = new();
    private readonly FaultyMessageBus faultyBus = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly CartMessages.ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly double totalPrice;
    private readonly CartMessages.ShoppingCartId cartId;
    private readonly OrderMessages.OrderId orderId;
    private readonly string orderReference;
    private readonly PaymentMessages.PaymentId paymentId;
    private readonly PaymentMessages.PaymentId retriedPaymentId;
    private readonly ShipmentMessages.ShipmentId shipmentId;
    private readonly OrderMessages.ProductItem[] orderedShipmentItems;
    private readonly ShipmentMessages.ProductItem[] shipmentItems;
    private readonly MessageFaults.Delay stockReservationDelay;

    private readonly DateTimeOffset now;
    private readonly TestStep[] cartWithShoes;
    private readonly TestStep[] checkedOutCart;
    private readonly TestStep[] orderWithOpenCheckout;
    private readonly TestStep[] paidOrder;
    private readonly TestStep[] sentOrder;
    private readonly TestStep[] orderWithTimedOutPayment;
    private readonly TestStep[] orderCanceledBeforeThePayment;
    private readonly TestStep[] orderCanceledWhileTheStockIsPending;
    private readonly TestStep[] orderClosedUnpaidWhileTheRetriedPaymentWaits;

    public PurchaseTests(CartsApi carts, OrdersApi orders, PaymentsApi payments, ShipmentsApi shipments)
    {
        this.carts = carts;
        this.orders = orders;
        this.payments = payments;
        this.shipments = shipments;

        totalPrice = shoes.Quantity * UnitPrice;
        cartId = CartMessages.ShoppingCartId.Of(customerId, 1);
        orderId = OrderMessages.OrderId.DerivedFrom(cartId.Value);
        orderReference = orderId.Value;
        paymentId = PaymentMessages.PaymentId.DerivedFrom(orderReference);
        retriedPaymentId = PaymentMessages.PaymentId.DerivedFrom(orderReference, 2);
        shipmentId = ShipmentMessages.ShipmentId.DerivedFrom(orderReference);
        orderedShipmentItems = [new OrderMessages.ProductItem(shoes.ProductId, shoes.Quantity)];
        shipmentItems = [new ShipmentMessages.ProductItem(shoes.ProductId, shoes.Quantity)];
        stockReservationDelay = new MessageFaults.Delay(
            MessageFaults.MessageMatch.Of(typeof(ShipmentMessages.StockReserved), customerId.ToString()),
            TimeSpan.FromSeconds(5));

        now = time.Now;
        cartWithShoes = [On(carts, AddProductItem(customerId, shoes.ProductId, shoes.Quantity))];
        checkedOutCart = Scenario(cartWithShoes, On(carts, CheckOut(customerId, WeakETag(0))));
        orderWithOpenCheckout = Scenario(checkedOutCart, On(orders, PayNow(customerId, orderId, paymentId)));
        paidOrder = Scenario(orderWithOpenCheckout, On(payments, ProviderConfirms(paymentId)));
        sentOrder = Scenario(paidOrder, On(shipments, WarehouseSendsThePackage(shipmentId)));
        orderWithTimedOutPayment = Scenario(checkedOutCart, time.Passes(PaymentValidity));
        orderCanceledBeforeThePayment = Scenario(orderWithOpenCheckout,
            On(orders, CancelOrder(customerId, orderId)));
        orderCanceledWhileTheStockIsPending = Scenario(
            cartWithShoes,
            TheStockReservationDelayIsOn(),
            WaitingForNothing(On(carts, CheckOut(customerId, WeakETag(0)))),
            WaitingForNothing(OrderIsPlaced()),
            WaitingForNothing(On(orders, CancelOrder(customerId, orderId))),
            TheStockReservationIsHeldByTheDelay());
        orderClosedUnpaidWhileTheRetriedPaymentWaits = Scenario(
            paidOrder,
            On(payments, ProviderRefusesEverythingAfterAuthorizing(paymentId)),
            On(shipments, WarehouseSendsThePackage(shipmentId)),
            time.Passes(TimeToPay - TimeSpan.FromHours(1)),
            On(orders, RetryOrderPayment(customerId, orderId)),
            On(orders, PayNow(customerId, orderId, retriedPaymentId)),
            time.Passes(TimeSpan.FromHours(1)));
    }

    private TestStep TheStockReservationDelayIsOn() =>
        Action(_ =>
        {
            messageFaults.SwitchOn(stockReservationDelay);
            return Task.CompletedTask;
        });

    private TestStep TheStockReservationIsHeldByTheDelay() =>
        HeldMessages.TheMessageIsDelayed(faultyBus);

    private TestStep OrderIsPlaced() =>
        RepeatedUntilSuccessful(On(orders, GetOrderStatus(customerId, orderId)));

    [Fact(Skip = NotImplemented)]
    public async Task CheckingOutTheCartPlacesTheOrderHoldsTheStockAndWaitsForTheCustomerToPay()
    {
        await carts.Given(cartWithShoes)
            .When(CheckOut(customerId, WeakETag(0)))
            .Then([
                ExpectResponse(Accepted),
                ExpectPublished(
                    CartCheckedOut(),
                    PlaceOrder(),
                    new OrderMessages.AuthorizePayment(paymentId.Value, orderReference, totalPrice, null, null),
                    new OrderMessages.ReserveStock(orderReference, orderedShipmentItems, null, null),
                    new ShipmentMessages.StockReserved(shipmentId.Value, orderReference, now),
                    new OrderMessages.RecordOrderStockReservation(orderId.Value, shipmentId.Value, now)),
                ExpectTrace(Span(
                    "http post /customers/{customerId}/shopping-carts/current/checkout",
                    Handled("CheckOutShoppingCart"),
                    Span(
                        "handle ShoppingCartCheckedOut",
                        Processed("project", "projection", "ShoppingCartSummaries"),
                        Processed("forward", "forwarder", "ShoppingCartExternalEventForwarder")),
                    Span(
                        "handle ShoppingCartCheckedOut",
                        Span(
                            "handle PlaceOrder",
                            Span(
                                "command.handle",
                                new Dictionary<string, string>
                                {
                                    ["eventdriven.command.type"] = "PlaceOrder",
                                    ["eventdriven.command.status"] = "success",
                                    ["eventdriven.command.event_types"] = "OrderPlaced",
                                    ["eventdriven.stream.name"] = OrderMessages.OrderFacade.MapToStreamId(orderId),
                                    ["eventdriven.stream.version.after"] = "0"
                                },
                                Span(
                                    "eventStore.appendToStream",
                                    new Dictionary<string, string>
                                    {
                                        ["eventdriven.eventstore.append.status"] = "success"
                                    })),
                            Span(
                                "handle OrderPlaced",
                                Span("handle AuthorizePayment", Handled("AuthorizePayment")),
                                Span("handle ReserveStock", Handled("ReserveStock"))))))),
                ExpectCorrelatedTrace(),
                ExpectCausation(Published(
                    CartCheckedOut(),
                    Sent(
                        PlaceOrder(),
                        Appended(
                            OrderPlaced(),
                            Sent(
                                new OrderMessages.AuthorizePayment(
                                    paymentId.Value, orderReference, totalPrice, null, null),
                                Appended(new PaymentMessages.PaymentEvent.PaymentAuthorizationRequested(
                                    paymentId.Value, orderReference, totalPrice, now, now + PaymentValidity))),
                            Sent(
                                new OrderMessages.ReserveStock(orderReference, orderedShipmentItems, null, null),
                                Appended(
                                    new ShipmentMessages.ShipmentEvent.StockReserved(
                                        shipmentId.Value, orderReference, shipmentItems, now),
                                    Published(
                                        new ShipmentMessages.StockReserved(shipmentId.Value, orderReference, now),
                                        Sent(new OrderMessages.RecordOrderStockReservation(
                                            orderId.Value, shipmentId.Value, now))))))))),
                ExpectMetric("eventdriven.command.handle",
                    new Dictionary<string, string> { ["eventdriven.command.type"] = "PlaceOrder" }, 1),
                ExpectAppended("OrderPlaced", 1),
                ExpectAppended("PaymentAuthorizationRequested", 1),
                ExpectAppended("StockReserved", 1)
            ], ct);

        paymentGateway.CallsFor(paymentId).ShouldBeEmpty();
    }

    [Fact(Skip = NeedsOgooreckCheck)]
    public Task TheFirstProductAddedThroughTheWebApiCarriesTheCustomerIdOfTheRequest() =>
        carts.Given()
            .When(AddProductItem(customerId, shoes.ProductId, shoes.Quantity))
            .Then([ExpectEveryMessageForTheCustomer()], ct);

    [Fact(Skip = NeedsOgooreckCheck)]
    public Task TheFirstProductAddedOnTheShopPageCarriesTheCustomerIdOfTheRequest() =>
        carts.Given()
            .When(AddToCartOnPage(customerId, shoes.ProductId, shoes.Quantity))
            .Then([ExpectEveryMessageForTheCustomer()], ct);

    [Fact(Skip = NeedsOgooreckCheck)]
    public Task EveryMessageOfACheckoutCarriesTheCustomerIdOfTheRequest() =>
        carts.Given(cartWithShoes)
            .When(CheckOut(customerId, WeakETag(0)))
            .Then([ExpectEveryMessageForTheCustomer()], ct);

    [Fact(Skip = NeedsOgooreckCheck)]
    public Task MessagesCausedByTheProvidersConfirmationTakeTheCustomerIdOverFromThePayment() =>
        payments.Given(orderWithOpenCheckout)
            .When(ProviderConfirms(paymentId))
            .Then([
                ExpectNoCustomerIdOn(typeof(PaymentMessages.ConfirmPaymentAuthorization)),
                ExpectEveryMessageForTheCustomer(typeof(PaymentMessages.ConfirmPaymentAuthorization))
            ], ct);

    [Fact(Skip = NotImplemented)]
    public Task CartPaymentAndShipmentCommandsRecordNoOrderMetrics() =>
        carts.Given(cartWithShoes)
            .When(CheckOut(customerId, WeakETag(0)))
            .Then([
                ExpectMetric("eventdriven.command.handle",
                    new Dictionary<string, string> { ["eventdriven.command.type"] = "CheckOutShoppingCart" }, 1),
                ExpectMetric("eventdriven.command.handle",
                    new Dictionary<string, string> { ["eventdriven.command.type"] = "AuthorizePayment" }, 1),
                ExpectMetric("eventdriven.command.handle",
                    new Dictionary<string, string> { ["eventdriven.command.type"] = "ReserveStock" }, 1),
                ExpectMetric("ecommerce.order.revenue", new Dictionary<string, string>(), 0),
                ExpectMetric("ecommerce.order.lead.time", new Dictionary<string, string>(), 0)
            ], ct);

    [Fact(Skip = NotImplemented)]
    public async Task PayingNowOpensACheckoutSessionAtTheProviderAndPublishesNothing()
    {
        await orders.Given(checkedOutCart)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectResponse(SeeOther), ExpectNothingPublished()], ct);

        paymentGateway.CallsFor(paymentId).Count.ShouldBe(1);
    }

    [Fact(Skip = NotImplemented)]
    public async Task TheProvidersConfirmationConfirmsTheOrderAndRequestsFulfillmentInThePayNowTrace()
    {
        await payments.Given(orderWithOpenCheckout)
            .When(ProviderConfirms(paymentId))
            .Then([
                ExpectPublished(
                    new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationValidity, null),
                    new PaymentMessages.PaymentAuthorized(orderReference, paymentId.Value, now),
                    new OrderMessages.RecordOrderPaymentAuthorization(orderId.Value, paymentId.Value, now),
                    new OrderMessages.RequestFulfillment(shipmentId.Value, null)),
                ExpectTrace(Span(
                    "http post /customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session",
                    Span(
                        "handle ConfirmPaymentAuthorization",
                        Handled("ConfirmPaymentAuthorization"),
                        Span("handle RequestFulfillment", Handled("RequestFulfillment"))))),
                ExpectCorrelatedTrace(),
                ExpectAppended("PaymentAuthorized", 1),
                ExpectAppended("OrderConfirmed", 1),
                ExpectMetric("ecommerce.order.lead.time",
                    new Dictionary<string, string> { ["ecommerce.order.stage"] = "paid" }, 1)
            ], ct);

        warehouse.RequestsFor(shipmentId).ShouldContain(request => request.StartsWith("request:"));
    }

    [Fact(Skip = NotImplemented)]
    public async Task TheCustomerIsChargedOnlyAfterThePackageWasSentAndThatCompletesTheOrder()
    {
        await shipments.Given(paidOrder)
            .When(WarehouseSendsThePackage(shipmentId))
            .Then([
                ExpectPublished(
                    new ShipmentMessages.ConfirmPackageSent(shipmentId.Value, Carrier, TrackingNumber, null),
                    new ShipmentMessages.PackageWasSent(shipmentId.Value, orderReference, Carrier, TrackingNumber,
                        now),
                    new OrderMessages.RecordOrderPackageSent(orderId.Value, Carrier, TrackingNumber, now),
                    new OrderMessages.CapturePayment(paymentId.Value, null),
                    new PaymentMessages.ConfirmPaymentCapture(paymentId.Value, null),
                    new PaymentMessages.PaymentCaptured(orderReference, paymentId.Value, now),
                    new OrderMessages.RecordOrderPaymentCapture(orderId.Value, paymentId.Value, now)),
                ExpectTrace(Span(
                    "http post /customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session",
                    Span(
                        "handle ConfirmPackageSent",
                        Span("handle CapturePayment", Handled("CapturePayment"))))),
                ExpectCorrelatedTrace(),
                ExpectAppended("PaymentCaptured", 1),
                ExpectAppended("OrderCompleted", 1),
                ExpectMetric("ecommerce.order.revenue", new Dictionary<string, string>(), 1),
                ExpectMetric("ecommerce.order.lead.time",
                    new Dictionary<string, string> { ["ecommerce.order.stage"] = "sent" }, 1),
                ExpectMetric("ecommerce.order.lead.time",
                    new Dictionary<string, string> { ["ecommerce.order.stage"] = "completed" }, 1)
            ], ct);

        paymentGateway.CallsFor(paymentId).ShouldContain(Capture(totalPrice));
    }

    [Fact(Skip = NotImplemented)]
    public Task TheDeliveryIsRecordedByTheShipmentOnlyBecauseTheOrderAlreadyCompleted() =>
        shipments.Given(sentOrder)
            .When(WarehouseDeliversThePackage(shipmentId))
            .Then([ExpectPublished(new ShipmentMessages.DeliverPackage(shipmentId.Value, null))], ct);

    [Fact(Skip = NotImplemented)]
    public Task ProductsOutOfStockAreRecordedAtCheckoutWhileThePaymentIsStillPending() =>
        carts.Given(
                On(shipments, WarehouseIsOutOf(shoes.ProductId)),
                On(carts, AddProductItem(customerId, shoes.ProductId, shoes.Quantity)))
            .When(CheckOut(customerId, WeakETag(0)))
            .Then([
                ExpectResponse(Accepted),
                ExpectPublished(
                    CartCheckedOut(),
                    PlaceOrder(),
                    new OrderMessages.AuthorizePayment(paymentId.Value, orderReference, totalPrice, null, null),
                    new OrderMessages.ReserveStock(orderReference, orderedShipmentItems, null, null),
                    new ShipmentMessages.ShipmentFailed(shipmentId.Value, orderReference,
                        ShipmentMessages.ShipmentFailed.FailureReason.ProductsOutOfStock, now),
                    new OrderMessages.RecordOrderShipmentFailure(orderId.Value,
                        OrderMessages.CancellationReason.ProductWasOutOfStock, now))
            ], ct);

    [Fact(Skip = NotImplemented)]
    public async Task ProductsOutOfStockWaitForThePaymentThenCancelTheOrderAndTheHoldWithoutCharging()
    {
        await payments.Given(
                On(shipments, WarehouseIsOutOf(shoes.ProductId)),
                On(carts, AddProductItem(customerId, shoes.ProductId, shoes.Quantity)),
                On(carts, CheckOut(customerId, WeakETag(0))),
                On(orders, PayNow(customerId, orderId, paymentId)))
            .When(ProviderConfirms(paymentId))
            .Then([
                ExpectPublished(
                    new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationValidity, null),
                    new PaymentMessages.PaymentAuthorized(orderReference, paymentId.Value, now),
                    new OrderMessages.RecordOrderPaymentAuthorization(orderId.Value, paymentId.Value, now),
                    new OrderMessages.CancelPayment(paymentId.Value, null))
            ], ct);

        paymentGateway.CallsFor(paymentId).ShouldContain("cancel");
    }

    [Fact(Skip = NotImplemented)]
    public async Task ARejectedFulfillmentCancelsTheOrderCancelsTheHoldAndReleasesTheStock()
    {
        await shipments.Given(paidOrder)
            .When(WarehouseRejectsTheRequest(shipmentId))
            .Then([
                ExpectPublished(
                    new ShipmentMessages.RejectFulfillment(shipmentId.Value, null),
                    new ShipmentMessages.ShipmentFailed(shipmentId.Value, orderReference,
                        ShipmentMessages.ShipmentFailed.FailureReason.FulfillmentRejected, now),
                    new OrderMessages.RecordOrderShipmentFailure(orderId.Value,
                        OrderMessages.CancellationReason.CouldNotShip, now),
                    new OrderMessages.CancelPayment(paymentId.Value, null),
                    new OrderMessages.ReleaseStock(shipmentId.Value, null)),
                ExpectCorrelatedTrace(),
                ExpectAppended("FulfillmentRejected", 1),
                ExpectAppended("OrderCanceled", 1),
                ExpectAppended("PaymentCanceled", 1),
                ExpectAppended("StockReleased", 1)
            ], ct);

        paymentGateway.CallsFor(paymentId).ShouldContain("cancel");
    }

    [Fact(Skip = NotImplemented)]
    public async Task ACustomerWhoNeverPaysLeavesTheOrderUnpaidWithTheStockStillHeld()
    {
        var timedOutAt = now + PaymentValidity;

        await payments.Given(orderWithOpenCheckout)
            .When(time.Passes(PaymentValidity))
            .Then([
                ExpectPublished(
                    new PaymentMessages.TimeOutPayment(paymentId.Value, timedOutAt),
                    new PaymentMessages.PaymentFailed(orderReference, paymentId.Value, timedOutAt),
                    new OrderMessages.RecordOrderPaymentFailure(orderId.Value, paymentId.Value, timedOutAt, null)),
                ExpectTrace(Span(
                    "http post /customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session",
                    Span(
                        "handle TimeOutPayment",
                        Handled("TimeOutPayment"),
                        Span("handle RecordOrderPaymentFailure", Handled("RecordOrderPaymentFailure"))))),
                ExpectCorrelatedTrace(),
                ExpectAppended("PaymentTimedOut", 1),
                ExpectAppended("OrderPaymentFailed", 1)
            ], ct);

        paymentGateway.CallsFor(paymentId).ShouldContain("expire-checkout-session");
    }

    [Fact(Skip = NotImplemented)]
    public Task AnAuthorizationArrivingAfterTheTimeoutChangesNothing() =>
        payments.Given(orderWithTimedOutPayment)
            .When(ProviderConfirms(paymentId))
            .Then([
                ExpectPublished(
                    new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationValidity, null))
            ], ct);

    [Fact(Skip = NotImplemented)]
    public Task RetryingAnUnpaidOrderAndPayingTheNewPaymentConfirmsIt()
    {
        var paidAgainAt = now + PaymentValidity;

        return payments.Given(
                orderWithTimedOutPayment,
                On(orders, RetryOrderPayment(customerId, orderId)),
                On(orders, PayNow(customerId, orderId, retriedPaymentId)))
            .When(ProviderConfirms(retriedPaymentId))
            .Then([
                ExpectPublished(
                    new PaymentMessages.ConfirmPaymentAuthorization(
                        retriedPaymentId.Value, now + AuthorizationValidity, null),
                    new PaymentMessages.PaymentAuthorized(orderReference, retriedPaymentId.Value, paidAgainAt),
                    new OrderMessages.RecordOrderPaymentAuthorization(
                        orderId.Value, retriedPaymentId.Value, paidAgainAt),
                    new OrderMessages.RequestFulfillment(shipmentId.Value, null))
            ], ct);
    }

    [Fact(Skip = NotImplemented)]
    public Task AnOrderStillUnpaidBeforeConfirmationWhenThePaymentIsDueIsCanceledAndTheStockReleased() =>
        orders.Given(orderWithTimedOutPayment)
            .When(time.Passes(TimeToPay))
            .Then([
                ExpectPublished(
                    new OrderMessages.CloseUnpaidOrder(orderId.Value, null),
                    new OrderMessages.ReleaseStock(shipmentId.Value, null))
            ], ct);

    [Fact(Skip = NotImplemented)]
    public Task TheCustomerCancelingAnUnpaidOrderReleasesTheStock() =>
        orders.Given(orderWithTimedOutPayment)
            .When(CancelOrder(customerId, orderId))
            .Then([
                ExpectResponse(Accepted),
                ExpectPublished(new OrderMessages.ReleaseStock(shipmentId.Value, null))
            ], ct);

    [Fact(Skip = NotImplemented)]
    public async Task CancelingBeforeTheAuthorizationAndThenPayingCancelsThePayment()
    {
        await payments.Given(orderCanceledBeforeThePayment)
            .When(ProviderConfirms(paymentId))
            .Then([
                ExpectPublished(
                    new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationValidity, null),
                    new PaymentMessages.PaymentAuthorized(orderReference, paymentId.Value, now),
                    new OrderMessages.RecordOrderPaymentAuthorization(orderId.Value, paymentId.Value, now),
                    new OrderMessages.CancelPayment(paymentId.Value, null)),
                ExpectCorrelatedTrace(),
                ExpectAppended("OrderPaymentReleaseRequested", 1),
                ExpectAppended("PaymentCanceled", 1)
            ], ct);

        paymentGateway.CallsFor(paymentId).ShouldContain("cancel");
    }

    [Fact(Skip = NeedsOgooreckCheck)]
    public Task AStockReservationThatArrivesAfterTheOrderWasCanceledIsReleased() =>
        shipments.Given(orderCanceledWhileTheStockIsPending)
            .When(time.Passes(stockReservationDelay.By))
            .Then([
                ExpectPublished(
                    new ShipmentMessages.StockReserved(shipmentId.Value, orderReference, now),
                    new OrderMessages.RecordOrderStockReservation(orderId.Value, shipmentId.Value, now),
                    new OrderMessages.ReleaseStock(shipmentId.Value, null)),
                ExpectAppended("OrderStockReleaseRequested", 1),
                ExpectAppended("StockReleased", 1)
            ], ct);

    [Fact(Skip = NotImplemented)]
    public Task APaymentCanceledAfterTheOrderWasCanceledIsNotLeftToExpire() =>
        payments.Given(orderCanceledBeforeThePayment, On(payments, ProviderConfirms(paymentId)))
            .When(time.Passes(AuthorizationValidity))
            .Then([ExpectNothingPublished(), ExpectNothingAppended()], ct);

    [Fact(Skip = NotImplemented)]
    public async Task AnAuthorizationDeliveredTwiceForACanceledOrderReleasesThePaymentOnce()
    {
        await orders.Given(orderCanceledBeforeThePayment, On(payments, ProviderConfirms(paymentId)))
            .When(Publish(new OrderMessages.PaymentAuthorized(orderReference, paymentId.Value, now)))
            .Then([
                ExpectPublished(
                    new OrderMessages.PaymentAuthorized(orderReference, paymentId.Value, now),
                    new OrderMessages.RecordOrderPaymentAuthorization(orderId.Value, paymentId.Value, now)),
                ExpectNothingAppended()
            ], ct);

        paymentGateway.CallsFor(paymentId).Count(call => call == "cancel").ShouldBe(1);
    }

    [Fact(Skip = NotImplemented)]
    public Task AFailedCaptureAfterThePackageWasSentWaitsForTheCustomerToPayAgain() =>
        shipments.Given(paidOrder, On(payments, ProviderRefusesEverythingAfterAuthorizing(paymentId)))
            .When(WarehouseSendsThePackage(shipmentId))
            .Then([
                ExpectPublished(
                    new ShipmentMessages.ConfirmPackageSent(shipmentId.Value, Carrier, TrackingNumber, null),
                    new ShipmentMessages.PackageWasSent(shipmentId.Value, orderReference, Carrier, TrackingNumber,
                        now),
                    new OrderMessages.RecordOrderPackageSent(orderId.Value, Carrier, TrackingNumber, now),
                    new OrderMessages.CapturePayment(paymentId.Value, null),
                    new PaymentMessages.FailPaymentCapture(paymentId.Value,
                        PaymentMessages.CaptureFailureReason.UnexpectedError, null),
                    new PaymentMessages.PaymentFailed(orderReference, paymentId.Value, now),
                    new OrderMessages.RecordOrderPaymentFailure(orderId.Value, paymentId.Value, now, null)),
                ExpectCorrelatedTrace(),
                ExpectAppended("PaymentCaptureFailed", 1),
                ExpectAppended("OrderPaymentFailed", 1)
            ], ct);

    [Fact(Skip = NotImplemented)]
    public Task TheCustomerPayingAgainAfterAFailedCaptureCompletesTheOrder() =>
        payments.Given(
                Scenario(
                    paidOrder,
                    On(payments, ProviderRefusesTheFirstCaptureOf(paymentId)),
                    On(shipments, WarehouseSendsThePackage(shipmentId))),
                On(orders, RetryOrderPayment(customerId, orderId)),
                On(orders, PayNow(customerId, orderId, retriedPaymentId)))
            .When(ProviderConfirms(retriedPaymentId))
            .Then([
                ExpectPublished(
                    new PaymentMessages.ConfirmPaymentAuthorization(
                        retriedPaymentId.Value, now + AuthorizationValidity, null),
                    new PaymentMessages.PaymentAuthorized(orderReference, retriedPaymentId.Value, now),
                    new OrderMessages.RecordOrderPaymentAuthorization(orderId.Value, retriedPaymentId.Value, now),
                    new OrderMessages.CapturePayment(retriedPaymentId.Value, null),
                    new PaymentMessages.ConfirmPaymentCapture(retriedPaymentId.Value, null),
                    new PaymentMessages.PaymentCaptured(orderReference, retriedPaymentId.Value, now),
                    new OrderMessages.RecordOrderPaymentCapture(orderId.Value, retriedPaymentId.Value, now))
            ], ct);

    [Fact(Skip = NotImplemented)]
    public Task AnOrderStillUnpaidAfterShippingWhenThePaymentIsDueIsClosedUnpaid() =>
        orders.Given(
                paidOrder,
                On(payments, ProviderRefusesEverythingAfterAuthorizing(paymentId)),
                On(shipments, WarehouseSendsThePackage(shipmentId)))
            .When(time.Passes(TimeToPay))
            .Then([ExpectPublished(new OrderMessages.CloseUnpaidOrder(orderId.Value, null))], ct);

    [Fact(Skip = NotImplemented)]
    public async Task PayingAfterTheOrderWasClosedUnpaidCapturesAndCompletesIt()
    {
        var paidAt = now + TimeToPay;

        await payments.Given(orderClosedUnpaidWhileTheRetriedPaymentWaits)
            .When(ProviderConfirms(retriedPaymentId))
            .Then([
                ExpectPublished(
                    new PaymentMessages.ConfirmPaymentAuthorization(
                        retriedPaymentId.Value, now + AuthorizationValidity, null),
                    new PaymentMessages.PaymentAuthorized(orderReference, retriedPaymentId.Value, paidAt),
                    new OrderMessages.RecordOrderPaymentAuthorization(orderId.Value, retriedPaymentId.Value, paidAt),
                    new OrderMessages.CapturePayment(retriedPaymentId.Value, null),
                    new PaymentMessages.ConfirmPaymentCapture(retriedPaymentId.Value, null),
                    new PaymentMessages.PaymentCaptured(orderReference, retriedPaymentId.Value, paidAt),
                    new OrderMessages.RecordOrderPaymentCapture(orderId.Value, retriedPaymentId.Value, paidAt)),
                ExpectAppended("OrderCompleted", 1),
                ExpectAppended("OrderClosedUnpaid", 0),
                ExpectAppended("PaymentAuthorizationExpired", 0)
            ], ct);

        paymentGateway.CallsFor(retriedPaymentId).ShouldContain(Capture(totalPrice));
    }

    [Fact(Skip = NotImplemented)]
    public Task APaymentWhoseCaptureFailedDoesNotTimeOutLater() =>
        payments.Given(
                paidOrder,
                On(payments, ProviderRefusesEverythingAfterAuthorizing(paymentId)),
                On(shipments, WarehouseSendsThePackage(shipmentId)))
            .When(time.Passes(PaymentValidity))
            .Then([ExpectNothingPublished()], ct);

    [Fact(Skip = NotImplemented)]
    public Task AnOrderIsNotClosedBeforeThePaymentIsDue() =>
        orders.Given(
                paidOrder,
                On(payments, ProviderRefusesEverythingAfterAuthorizing(paymentId)),
                On(shipments, WarehouseSendsThePackage(shipmentId)))
            .When(time.Passes(TimeToPay - TimeSpan.FromMinutes(1)))
            .Then([ExpectNothingPublished()], ct);

    private static TestStep On<TProgram>(ApiSpecification<TProgram> api, TestStep step) where TProgram : class =>
        Action(context => api.Given(step).When(Action(_ => Task.CompletedTask)).Then([], context.CancellationToken));

    private static TestStep WaitingForNothing(TestStep step) =>
        Action(_ => throw new NotImplementedException("Ogooreck has no step that skips catching up"));

    private static TestStep RepeatedUntilSuccessful(TestStep step) =>
        Action(_ => throw new NotImplementedException("Ogooreck repeats only the When request, with Eventually"));

    private static Expectation ExpectEveryMessageForTheCustomer(params Type[] sentFromOutside) =>
        throw new NotImplementedException("Ogooreck cannot check the customer id in the metadata of each message");

    private static Expectation ExpectNoCustomerIdOn(Type messageType) =>
        throw new NotImplementedException("Ogooreck cannot check the customer id in the metadata of a message");

    private static ExpectedSpan Processed(string verb, string processorType, string processorName) =>
        Span($"{verb} {processorName}",
            new Dictionary<string, string>
            {
                ["eventdriven.processor.type"] = processorType,
                ["eventdriven.processor.name"] = processorName
            });

    private static ExpectedSpan Handled(string commandType) =>
        Span("command.handle",
            new Dictionary<string, string>
            {
                ["eventdriven.command.type"] = commandType,
                ["eventdriven.command.status"] = "success"
            });

    private static Expectation ExpectAppended(string eventType, double count) =>
        ExpectMetric("eventdriven.event.appending.count",
            new Dictionary<string, string> { ["eventdriven.event.type"] = eventType }, count);

    private static string Capture(double amount) =>
        string.Create(CultureInfo.InvariantCulture, $"capture:{amount}");

    private TestStep ProviderConfirms(PaymentMessages.PaymentId paymentId) =>
        Publish(new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationValidity, null));

    private CartMessages.ShoppingCartCheckedOut CartCheckedOut() =>
        new(cartId.Value, customerId, [new CartMessages.PricedProductItem(shoes, UnitPrice)], totalPrice, now);

    private OrderMessages.OrderEvent.OrderPlaced OrderPlaced() =>
        new(orderId.Value, cartId.Value, customerId,
            [new OrderItems.PricedProductItem(shoes.ProductId, shoes.Quantity, UnitPrice)], totalPrice, now);

    private OrderMessages.PlaceOrder PlaceOrder() =>
        new(orderId.Value, cartId.Value, customerId,
            [new OrderItems.PricedProductItem(shoes.ProductId, shoes.Quantity, UnitPrice)], totalPrice, null);
}
