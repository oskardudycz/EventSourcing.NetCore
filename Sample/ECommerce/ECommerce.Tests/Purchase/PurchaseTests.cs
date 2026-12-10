using System.Globalization;
using Core.Messaging.Faults;
using Microsoft.Extensions.DependencyInjection;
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
using SandboxPaymentGateway = Payments.Sandbox.SandboxPaymentGateway;
using SandboxWarehouse = Shipments.Sandbox.SandboxWarehouse;
using ShipmentMessages = Shipments.Messaging;

namespace ECommerce.Tests.Purchase;

public abstract class PurchaseTests: IAsyncDisposable
{
    private const double UnitPrice = DefaultPrices.UnitPrice;
    private static readonly TimeSpan PaymentValidity = TimeSpan.FromHours(24);
    private static readonly TimeSpan TimeToPay = TimeSpan.FromDays(7);
    private static readonly TimeSpan AuthorizationValidity = TimeSpan.FromDays(7);
    private static readonly TimeSpan PastEveryDeadline = TimeSpan.FromDays(30);

    protected readonly ShopApps shop;
    protected readonly CartsApi carts;
    protected readonly OrdersApi orders;
    protected readonly PaymentsApi payments;
    protected readonly ShipmentsApi shipments;
    private readonly Time time;
    private readonly MessageFaults messageFaults;
    protected readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private int messagesFrom;

    protected readonly Guid customerId = Guid.NewGuid();
    private readonly CartMessages.ProductItem shoes = new(Guid.NewGuid(), 2);
    protected readonly double totalPrice;
    private readonly CartMessages.ShoppingCartId cartId;
    protected readonly OrderMessages.OrderId orderId;
    private readonly string orderReference;
    protected readonly PaymentMessages.PaymentId paymentId;
    private readonly PaymentMessages.PaymentId retriedPaymentId;
    protected readonly ShipmentMessages.ShipmentId shipmentId;
    protected readonly OrderMessages.ProductItem[] orderedShipmentItems;
    private readonly ShipmentMessages.ProductItem[] shipmentItems;
    private readonly MessageFaults.Delay stockReservationDelay;

    protected readonly DateTimeOffset now;
    protected readonly TestStep[] cartWithShoes;
    private readonly TestStep[] checkedOutCart;
    private readonly TestStep[] orderWithOpenCheckout;
    protected readonly TestStep[] paidOrder;
    private readonly TestStep[] sentOrder;
    private readonly TestStep[] orderWithTimedOutPayment;
    private readonly TestStep[] orderCanceledBeforeThePayment;
    private readonly TestStep[] orderCanceledWhileTheStockIsPending;
    private readonly TestStep[] orderClosedUnpaidWhileTheRetriedPaymentWaits;

    protected PurchaseTests(ShopApps shop)
    {
        this.shop = shop;
        carts = shop.Carts;
        orders = shop.Orders;
        payments = shop.Payments;
        shipments = shop.Shipments;
        time = shop.Time;
        messageFaults = shop.Faults;
        shop.RecordOnlyMessagesAbout(customerId.ToString());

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
        checkedOutCart = Scenario(cartWithShoes, On(carts, CheckOut(customerId, WeakETag(1))));
        orderWithOpenCheckout = Scenario(checkedOutCart, On(orders, PayNow(customerId, orderId, paymentId)));
        paidOrder = Scenario(orderWithOpenCheckout, On(payments, ProviderConfirms(paymentId)));
        sentOrder = Scenario(paidOrder, On(shipments, WarehouseSendsThePackage(shipmentId)));
        orderWithTimedOutPayment = Scenario(checkedOutCart, time.Passes(PaymentValidity));
        orderCanceledBeforeThePayment = Scenario(orderWithOpenCheckout,
            On(orders, CancelOrder(customerId, orderId)));
        orderCanceledWhileTheStockIsPending = Scenario(
            cartWithShoes,
            TheStockReservationDelayIsOn(),
            On(carts, CheckOut(customerId, WeakETag(1))),
            OrderIsPlaced(),
            On(orders, CancelOrder(customerId, orderId)),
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

    public async ValueTask DisposeAsync() =>
        await payments.Given(time.Passes(PastEveryDeadline)).When(Action(_ => Task.CompletedTask)).Then([], ct);

    private TestStep TheStockReservationDelayIsOn() =>
        Action(_ =>
        {
            messageFaults.SwitchOn(stockReservationDelay);
            return Task.CompletedTask;
        });

    private TestStep TheStockReservationIsHeldByTheDelay() =>
        Action(step => FaultyBus.WhenDelayedMessages(1, step.CancellationToken));

    private TestStep OrderIsPlaced() =>
        On(orders, GetOrderStatus(customerId, orderId));

    protected SandboxPaymentGateway PaymentGateway => payments.Services.GetRequiredService<SandboxPaymentGateway>();

    private SandboxWarehouse Warehouse => shipments.Services.GetRequiredService<SandboxWarehouse>();

    private FaultyMessageBus FaultyBus => shipments.Services.GetRequiredService<FaultyMessageBus>();

    protected Expectation ExpectPublished(params object[] expected) =>
        ExpectPublishedIn(shop.Published, expected);

    protected Expectation ExpectNothingPublished() =>
        ExpectNothingPublishedIn(shop.Published);

    [Fact]
    public async Task CheckingOutTheCartPlacesTheOrderHoldsTheStockAndWaitsForTheCustomerToPay()
    {
        await carts.Given(cartWithShoes)
            .When(CheckOut(customerId, WeakETag(1)))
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
                    "POST /customers/{customerId}/shopping-carts/current/checkout",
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
                                    ["eventdriven.stream.version.after"] = "1"
                                },
                                Span(
                                    "eventStore.appendToStream",
                                    new Dictionary<string, string>
                                    {
                                        ["eventdriven.eventstore.append.status"] = "success"
                                    })),
                            Span(
                                "handle OrderPlaced",
                                Span("process OrderSaga"),
                                Span("handle AuthorizePayment"),
                                Span("handle ReserveStock")))))),
                ExpectCorrelatedTrace(),
                ExpectMetric("eventdriven.command.handle",
                    new Dictionary<string, string> { ["eventdriven.command.type"] = "PlaceOrder" }, 1)
            ], ct);

        PaymentGateway.CallsFor(paymentId).ShouldBeEmpty();
    }

    [Fact]
    public async Task TheFirstProductAddedThroughTheWebApiCarriesTheCustomerIdOfTheRequest()
    {
        await carts.Given(MessagesFromHere())
            .When(AddProductItem(customerId, shoes.ProductId, shoes.Quantity))
            .Then([], ct);

        ExpectEveryMessageForTheCustomer();
    }

    [Fact]
    public async Task TheFirstProductAddedOnTheShopPageCarriesTheCustomerIdOfTheRequest()
    {
        await carts.Given(MessagesFromHere())
            .When(AddToCartOnPage(customerId, shoes.ProductId, shoes.Quantity))
            .Then([], ct);

        ExpectEveryMessageForTheCustomer();
    }

    [Fact]
    public async Task EveryMessageOfACheckoutCarriesTheCustomerIdOfTheRequest()
    {
        await carts.Given(cartWithShoes, MessagesFromHere())
            .When(CheckOut(customerId, WeakETag(1)))
            .Then([], ct);

        ExpectEveryMessageForTheCustomer();
    }

    [Fact]
    public Task ACheckoutIsCountedOnItsChannelAndOnTheQueueThatHandlesIt() =>
        carts.Given(cartWithShoes)
            .When(CheckOut(customerId, WeakETag(1)))
            .Then([
                ExpectMetric("messaging.client.sent.messages",
                    new Dictionary<string, string> { ["messaging.destination.name"] = "shopping_carts-external" }, 1),
                ExpectMetric("messaging.process.duration",
                    new Dictionary<string, string> { ["messaging.destination.name"] = "orders-shopping_carts-external" },
                    1)
            ], ct);

    [Fact]
    public async Task MessagesCausedByTheProvidersConfirmationTakeTheCustomerIdOverFromThePayment()
    {
        await payments.Given(orderWithOpenCheckout, MessagesFromHere())
            .When(ProviderConfirms(paymentId))
            .Then([], ct);

        ExpectNoCustomerIdOn(typeof(PaymentMessages.ConfirmPaymentAuthorization));
        ExpectEveryMessageForTheCustomer(typeof(PaymentMessages.ConfirmPaymentAuthorization));
    }

    [Fact]
    public Task CartPaymentAndShipmentCommandsRecordNoOrderMetrics() =>
        carts.Given(cartWithShoes)
            .When(CheckOut(customerId, WeakETag(1)))
            .Then([
                ExpectPublished(
                    CartCheckedOut(),
                    PlaceOrder(),
                    new OrderMessages.AuthorizePayment(paymentId.Value, orderReference, totalPrice, null, null),
                    new OrderMessages.ReserveStock(orderReference, orderedShipmentItems, null, null),
                    new ShipmentMessages.StockReserved(shipmentId.Value, orderReference, now),
                    new OrderMessages.RecordOrderStockReservation(orderId.Value, shipmentId.Value, now)),
                ExpectTrace(Span(
                    "POST /customers/{customerId}/shopping-carts/current/checkout",
                    Span(
                        "handle ShoppingCartCheckedOut",
                        Span(
                            "handle PlaceOrder",
                            Span(
                                "handle OrderPlaced",
                                Span("process OrderSaga"),
                                Span("handle AuthorizePayment"),
                                Span("handle ReserveStock")))))),
                ExpectMetric("eventdriven.command.handle",
                    new Dictionary<string, string> { ["eventdriven.command.type"] = "CheckOutShoppingCart" }, 1),
                ExpectMetric("eventdriven.command.handle",
                    new Dictionary<string, string> { ["eventdriven.command.type"] = "AuthorizePayment" }, 1),
                ExpectMetric("eventdriven.command.handle",
                    new Dictionary<string, string> { ["eventdriven.command.type"] = "ReserveStock" }, 1),
                ExpectMetric("ecommerce.order.revenue", new Dictionary<string, string>(), 0),
                ExpectMetric("ecommerce.order.lead.time", new Dictionary<string, string>(), 0)
            ], ct);

    [Fact]
    public async Task PayingNowOpensACheckoutSessionAtTheProviderAndPublishesNothing()
    {
        await orders.Given(checkedOutCart)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectResponse(SeeOther), ExpectNothingPublished()], ct);

        PaymentGateway.CallsFor(paymentId).Count.ShouldBe(1);
    }

    [Fact]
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
                ExpectTrace(Span("handle ConfirmPaymentAuthorization", Span("handle RequestFulfillment"))),
                ExpectCorrelatedTrace(),
                ExpectMetric("ecommerce.order.lead.time",
                    new Dictionary<string, string> { ["ecommerce.order.stage"] = "paid" }, 1)
            ], ct);

        Warehouse.RequestsFor(shipmentId).ShouldContain(request => request.StartsWith("request:"));
    }

    [Fact]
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
                ExpectTrace(Span("handle ConfirmPackageSent", Span("handle CapturePayment"))),
                ExpectCorrelatedTrace(),
                ExpectMetric("ecommerce.order.revenue", new Dictionary<string, string>(), 1),
                ExpectMetric("ecommerce.order.lead.time",
                    new Dictionary<string, string> { ["ecommerce.order.stage"] = "sent" }, 1),
                ExpectMetric("ecommerce.order.lead.time",
                    new Dictionary<string, string> { ["ecommerce.order.stage"] = "completed" }, 1)
            ], ct);

        PaymentGateway.CallsFor(paymentId).ShouldContain(Capture(totalPrice));
    }

    [Fact]
    public Task TheDeliveryIsRecordedByTheShipmentOnlyBecauseTheOrderAlreadyCompleted() =>
        shipments.Given(sentOrder)
            .When(WarehouseDeliversThePackage(shipmentId))
            .Then([ExpectPublished(new ShipmentMessages.DeliverPackage(shipmentId.Value, null))], ct);

    [Fact]
    public Task ProductsOutOfStockAreRecordedAtCheckoutWhileThePaymentIsStillPending() =>
        carts.Given(
                On(shipments, WarehouseIsOutOf(shoes.ProductId)),
                On(carts, AddProductItem(customerId, shoes.ProductId, shoes.Quantity)))
            .When(CheckOut(customerId, WeakETag(1)))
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

    [Fact]
    public async Task ProductsOutOfStockWaitForThePaymentThenCancelTheOrderAndTheHoldWithoutCharging()
    {
        await payments.Given(
                On(shipments, WarehouseIsOutOf(shoes.ProductId)),
                On(carts, AddProductItem(customerId, shoes.ProductId, shoes.Quantity)),
                On(carts, CheckOut(customerId, WeakETag(1))),
                On(orders, PayNow(customerId, orderId, paymentId)))
            .When(ProviderConfirms(paymentId))
            .Then([
                ExpectPublished(
                    new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationValidity, null),
                    new PaymentMessages.PaymentAuthorized(orderReference, paymentId.Value, now),
                    new OrderMessages.RecordOrderPaymentAuthorization(orderId.Value, paymentId.Value, now),
                    new OrderMessages.CancelPayment(paymentId.Value, null))
            ], ct);

        PaymentGateway.CallsFor(paymentId).ShouldContain("cancel");
    }

    [Fact]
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
                ExpectCorrelatedTrace()
            ], ct);

        PaymentGateway.CallsFor(paymentId).ShouldContain("cancel");
    }

    [Fact(Skip = "TODO: unskip once Ogooreck counts the work that a worker command, started in its own trace linked to the step, goes on to do")]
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
                    "POST /customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session",
                    Span(
                        "handle TimeOutPayment",
                        Handled("TimeOutPayment"),
                        Span("handle RecordOrderPaymentFailure", Handled("RecordOrderPaymentFailure"))))),
                ExpectCorrelatedTrace()
            ], ct);

        PaymentGateway.CallsFor(paymentId).ShouldContain("expire-checkout-session");
    }

    [Fact]
    public Task AnAuthorizationArrivingAfterTheTimeoutChangesNothing() =>
        payments.Given(orderWithTimedOutPayment)
            .When(ProviderConfirms(paymentId))
            .Then([
                ExpectPublished(
                    new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationValidity, null))
            ], ct);

    [Fact]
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

    [Fact(Skip = "TODO: unskip once Ogooreck counts the work that a worker command, started in its own trace linked to the step, goes on to do")]
    public Task AnOrderStillUnpaidBeforeConfirmationWhenThePaymentIsDueIsCanceledAndTheStockReleased() =>
        orders.Given(orderWithTimedOutPayment)
            .When(time.Passes(TimeToPay))
            .Then([
                ExpectPublished(
                    new OrderMessages.CloseUnpaidOrder(orderId.Value, null),
                    new OrderMessages.ReleaseStock(shipmentId.Value, null)),
                ExpectTrace(Span(
                    "handle RecordOrderPaymentFailure",
                    Span(
                        "handle CloseUnpaidOrder",
                        Handled("CloseUnpaidOrder"),
                        Span("handle ReleaseStock", Handled("ReleaseStock"))))),
                ExpectCorrelatedTrace()
            ], ct);

    [Fact]
    public Task TwoOrdersStillUnpaidWhenThePaymentIsDueAreCanceledEachInItsOwnFlow() =>
        orders.Given(
                orderWithTimedOutPayment,
                On(carts, AddProductItem(customerId, shoes.ProductId, shoes.Quantity)),
                On(carts, CheckOut(customerId, WeakETag(1))),
                time.Passes(PaymentValidity))
            .When(time.Passes(TimeToPay))
            .Then([ExpectCorrelatedTrace()], ct);

    [Fact]
    public Task TheCustomerCancelingAnUnpaidOrderReleasesTheStock() =>
        orders.Given(orderWithTimedOutPayment)
            .When(CancelOrder(customerId, orderId))
            .Then([
                ExpectResponse(Accepted),
                ExpectPublished(new OrderMessages.ReleaseStock(shipmentId.Value, null))
            ], ct);

    [Fact]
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
                ExpectCorrelatedTrace()
            ], ct);

        PaymentGateway.CallsFor(paymentId).ShouldContain("cancel");
    }

    [Fact]
    public async Task AStockReservationThatArrivesAfterTheOrderWasCanceledIsReleased()
    {
        await shipments.Given(orderCanceledWhileTheStockIsPending, MessagesFromHere())
            .When(time.Passes(stockReservationDelay.By))
            .Then([], ct);

        ExpectSentSinceTheMarker(
            new ShipmentMessages.StockReserved(shipmentId.Value, orderReference, now),
            new OrderMessages.RecordOrderStockReservation(orderId.Value, shipmentId.Value, now),
            new OrderMessages.ReleaseStock(shipmentId.Value, null));
    }

    [Fact]
    public async Task APaymentCanceledAfterTheOrderWasCanceledIsNotLeftToExpire()
    {
        await payments.Given(orderCanceledBeforeThePayment, On(payments, ProviderConfirms(paymentId)), MessagesFromHere())
            .When(time.Passes(AuthorizationValidity))
            .Then([ExpectNothingPublished(), ExpectNothingAppendedIn(payments.Appended)], ct);

        ExpectNothingSentSinceTheMarker();
    }

    [Fact]
    public async Task AnAuthorizationDeliveredTwiceForACanceledOrderReleasesThePaymentOnce()
    {
        await orders.Given(orderCanceledBeforeThePayment, On(payments, ProviderConfirms(paymentId)))
            .When(Publish(new OrderMessages.PaymentAuthorized(orderReference, paymentId.Value, now)))
            .Then([
                ExpectPublished(
                    new OrderMessages.PaymentAuthorized(orderReference, paymentId.Value, now),
                    new OrderMessages.RecordOrderPaymentAuthorization(orderId.Value, paymentId.Value, now)),
                ExpectNothingAppendedIn(orders.Appended)
            ], ct);

        PaymentGateway.CallsFor(paymentId).Count(call => call == "cancel").ShouldBe(1);
    }

    [Fact]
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
                ExpectCorrelatedTrace()
            ], ct);

    [Fact]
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

    [Fact]
    public Task AnOrderStillUnpaidAfterShippingWhenThePaymentIsDueIsClosedUnpaid() =>
        orders.Given(
                paidOrder,
                On(payments, ProviderRefusesEverythingAfterAuthorizing(paymentId)),
                On(shipments, WarehouseSendsThePackage(shipmentId)))
            .When(time.Passes(TimeToPay))
            .Then([ExpectPublished(new OrderMessages.CloseUnpaidOrder(orderId.Value, null))], ct);

    [Fact]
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
                    new OrderMessages.RecordOrderPaymentCapture(orderId.Value, retriedPaymentId.Value, paidAt))
            ], ct);

        PaymentGateway.CallsFor(retriedPaymentId).ShouldContain(Capture(totalPrice));
    }

    [Fact]
    public Task APaymentWhoseCaptureFailedDoesNotTimeOutLater() =>
        payments.Given(
                paidOrder,
                On(payments, ProviderRefusesEverythingAfterAuthorizing(paymentId)),
                On(shipments, WarehouseSendsThePackage(shipmentId)))
            .When(time.Passes(PaymentValidity))
            .Then([ExpectNothingPublished()], ct);

    [Fact]
    public Task AnOrderIsNotClosedBeforeThePaymentIsDue() =>
        orders.Given(
                paidOrder,
                On(payments, ProviderRefusesEverythingAfterAuthorizing(paymentId)),
                On(shipments, WarehouseSendsThePackage(shipmentId)))
            .When(time.Passes(TimeToPay - TimeSpan.FromMinutes(1)))
            .Then([ExpectNothingPublished()], ct);

    protected TestStep MessagesFromHere() =>
        Action(_ =>
        {
            messagesFrom = shop.Customers.Count;
            return Task.CompletedTask;
        });

    private void ExpectEveryMessageForTheCustomer(params Type[] sentFromOutside)
    {
        var messages = shop.Customers.Since(messagesFrom)
            .Where(published => IsAbout(published.Message))
            .Where(published => !sentFromOutside.Any(type => type.IsInstanceOfType(published.Message)))
            .ToList();

        messages.ShouldNotBeEmpty();
        messages.Where(published => published.CustomerId != customerId.ToString()).ShouldBeEmpty();
    }

    protected void ExpectSentSinceTheMarker(params object[] expected) =>
        shop.Customers.Since(messagesFrom)
            .Select(sent => sent.Message)
            .Where(message => IsAbout(message) && expected.Any(one => one.GetType() == message.GetType()))
            .ShouldBe(expected);

    private void ExpectNothingSentSinceTheMarker() =>
        shop.Customers.Since(messagesFrom).Select(sent => sent.Message).Where(IsAbout).ShouldBeEmpty();

    private void ExpectNoCustomerIdOn(Type messageType) =>
        shop.Customers.Since(messagesFrom)
            .Where(published => IsAbout(published.Message))
            .Where(published => messageType.IsInstanceOfType(published.Message))
            .ShouldHaveSingleItem().CustomerId.ShouldBeNull();

    private bool IsAbout(object message) =>
        message.ToString()!.Contains(customerId.ToString(), StringComparison.Ordinal);

    private static ExpectedSpan Handled(string commandType) =>
        Span("command.handle",
            new Dictionary<string, string>
            {
                ["eventdriven.command.type"] = commandType,
                ["eventdriven.command.status"] = "success"
            });

    private static string Capture(double amount) =>
        string.Create(CultureInfo.InvariantCulture, $"capture:{amount}");

    private TestStep ProviderConfirms(PaymentMessages.PaymentId paymentId) =>
        Publish(new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationValidity, null));

    protected CartMessages.ShoppingCartCheckedOut CartCheckedOut() =>
        new(cartId.Value, customerId, [new CartMessages.PricedProductItem(shoes, UnitPrice)], totalPrice, now);

    private OrderMessages.OrderEvent.OrderPlaced OrderPlaced() =>
        new(orderId, cartId.Value, customerId,
            [new OrderItems.PricedProductItem(shoes.ProductId, shoes.Quantity, UnitPrice)], totalPrice, now);

    protected OrderMessages.PlaceOrder PlaceOrder() =>
        new(orderId.Value, cartId.Value, customerId,
            [new OrderItems.PricedProductItem(shoes.ProductId, shoes.Quantity, UnitPrice)], totalPrice, null);
}
