using System.Globalization;
using Ogooreck.API;
using Orders.Messaging;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Orders.Api.Tests.CustomerOrders.OrderRequests;
using static Orders.Api.Tests.CustomerOrders.PaymentRequests;
using static Orders.Api.Tests.CustomerOrders.ShipmentRequests;

namespace Orders.Api.Tests.CustomerOrders;

public abstract class OrdersApiTests
{
    private const string NotImplemented = "Not implemented: orders module";
    private const string NeedsOgooreckCheck = "Not implemented: orders module; needs an Ogooreck check that it cannot make yet";
    private const double UnitPrice = 100;
    private static readonly TimeSpan CheckoutSessionLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan AuthorizationValidity = TimeSpan.FromDays(7);

    private readonly OrdersApi api;
    private readonly Time time = new();
    private readonly SandboxPaymentGateway paymentGateway = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly ShoppingCartCheckedOut.ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly double totalPrice;
    private readonly ShoppingCartId cartId;
    private readonly OrderId orderId;
    private readonly PaymentId paymentId;
    private readonly PaymentId retriedPaymentId;
    private readonly ShipmentId shipmentId;

    private readonly TestStep[] placedOrder;
    private readonly TestStep[] orderWithFailedPayment;
    private readonly TestStep[] orderWithOpenCheckout;
    private readonly TestStep[] paidOrder;
    private readonly TestStep[] completedOrder;

    private OrdersApiTests(OrdersApi api)
    {
        this.api = api;
        totalPrice = shoes.Quantity * UnitPrice;
        cartId = ShoppingCartId.Of(customerId, 1);
        orderId = OrderId.DerivedFrom(cartId.Value);
        paymentId = PaymentId.DerivedFrom(orderId.Value);
        retriedPaymentId = PaymentId.DerivedFrom(orderId.Value, 2);
        shipmentId = ShipmentId.DerivedFrom(orderId.Value);

        placedOrder = [Publish(CheckedOut(customerId, cartId))];
        orderWithFailedPayment = Scenario(placedOrder,
            Publish(new PaymentFailed(orderId.Value, paymentId.Value, time.Now)));
        orderWithOpenCheckout = Scenario(placedOrder, PayNow(customerId, orderId, paymentId));
        paidOrder = Scenario(orderWithOpenCheckout,
            Publish(new ConfirmPaymentAuthorization(paymentId.Value, time.Now + AuthorizationValidity, null)));
        completedOrder = Scenario(paidOrder, WarehouseSendsThePackage(shipmentId));
    }

    public class CancellingOrder(OrdersApi api): OrdersApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public Task CancelOrder_Succeeds_WithAcceptedAndReleasesTheStock_ForUnpaidOrder() =>
            api.Given(placedOrder)
                .When(CancelOrder(customerId, orderId))
                .Then([ExpectResponse(Accepted), ExpectPublished(new ReleaseStock(shipmentId.Value, null))], ct);

        [Fact(Skip = NotImplemented)]
        public Task CancelOrder_Succeeds_WithAcceptedButChangesNothing_ForCompletedOrder() =>
            api.Given(completedOrder)
                .When(CancelOrder(customerId, orderId))
                .Then([ExpectResponse(Accepted), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task CancelOrder_Succeeds_WithAcceptedButChangesNothing_ForPaidOrderNotSentYet() =>
            api.Given(paidOrder)
                .When(CancelOrder(customerId, orderId))
                .Then([ExpectResponse(Accepted), ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task CancelOrder_Fails_WithNotFound_ForUnknownOrder() =>
            api.Given()
                .When(CancelOrder(customerId, orderId))
                .Then([ExpectError(NotFound)], ct);
    }

    public class ReceivingMessages(OrdersApi api): OrdersApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public Task CustomerCommandsArrivingOnTheBusAreIgnored_BecauseOnlyTheCustomerSendsThem() =>
            api.Given(orderWithFailedPayment)
                .When(Publish(
                    new Messaging.RetryOrderPayment(orderId.Value, null),
                    new Messaging.CancelOrder(orderId.Value, CancellationReason.Requested, null)))
                .Then([ExpectNothingAppended()], ct);
    }

    public class RetryingOrderPayment(OrdersApi api): OrdersApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public Task RetryOrderPayment_Succeeds_WithANewPaymentToAuthorize_AfterThePaymentFailed() =>
            api.Given(orderWithFailedPayment)
                .When(RetryOrderPayment(customerId, orderId))
                .Then([
                    ExpectResponse(Accepted),
                    ExpectPublished(new AuthorizePayment(retriedPaymentId.Value, orderId.Value, totalPrice, null, null))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task RetryOrderPayment_Succeeds_WithAcceptedButChangesNothing_ForPendingPayment() =>
            api.Given(placedOrder)
                .When(RetryOrderPayment(customerId, orderId))
                .Then([ExpectResponse(Accepted), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task RetryOrderPayment_Fails_WithNotFound_ForUnknownOrder() =>
            api.Given()
                .When(RetryOrderPayment(customerId, orderId))
                .Then([ExpectError(NotFound)], ct);
    }

    public class PayingNow(OrdersApi api): OrdersApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public async Task PayNow_Succeeds_WithSeeOtherToTheProvidersPage_ForASessionThatTheProviderOpened()
        {
            var orderStatusPage = $"http://localhost/shop/customers/{customerId}/orders/{orderId.Tail}";

            await api.Given(placedOrder)
                .When(PayNow(customerId, orderId, paymentId))
                .Then([ExpectResponse(SeeOther, Location(CheckoutPageOf(paymentId)))], ct);

            paymentGateway.CallsFor(paymentId).ShouldBe([
                string.Create(CultureInfo.InvariantCulture,
                    $"checkout-session:{totalPrice}:{orderStatusPage}:{orderStatusPage}:{time.Now + CheckoutSessionLifetime:O}")
            ]);
        }

        [Fact(Skip = NotImplemented)]
        public async Task PayNow_Succeeds_WithTheSameSession_WhileItIsOpen()
        {
            await api.Given(orderWithOpenCheckout, time.Passes(CheckoutSessionLifetime - TimeSpan.FromMinutes(1)))
                .When(PayNow(customerId, orderId, paymentId))
                .Then([ExpectResponse(SeeOther)], ct);

            paymentGateway.CallsFor(paymentId).Count.ShouldBe(1);
        }

        [Fact(Skip = NotImplemented)]
        public async Task PayNow_Succeeds_WithANewSessionForTheSamePayment_OnceTheOpenOneExpired()
        {
            await api.Given(orderWithOpenCheckout, time.Passes(CheckoutSessionLifetime))
                .When(PayNow(customerId, orderId, paymentId))
                .Then([ExpectResponse(SeeOther)], ct);

            paymentGateway.CallsFor(paymentId).Count.ShouldBe(2);
        }

        [Fact(Skip = NotImplemented)]
        public Task PayNow_Fails_WithConflict_ForPaidPayment() =>
            api.Given(paidOrder)
                .When(PayNow(customerId, orderId, paymentId))
                .Then([ExpectError(Conflict), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task PayNow_Fails_WithBadGatewayAndRecordsNothing_WhenTheProviderIsUnreachable() =>
            api.Given(placedOrder, ProviderIsUnreachableFor(paymentId))
                .When(PayNow(customerId, orderId, paymentId))
                .Then([ExpectError(BadGateway), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task PayNow_Fails_WithNotFound_ForPaymentOfAnotherOrder()
        {
            var otherCustomerId = Guid.NewGuid();
            var otherCartId = ShoppingCartId.Of(otherCustomerId, 1);
            var otherPaymentId = PaymentId.DerivedFrom(OrderId.DerivedFrom(otherCartId.Value).Value);

            return api.Given(placedOrder, Publish(CheckedOut(otherCustomerId, otherCartId)))
                .When(PayNow(customerId, orderId, otherPaymentId))
                .Then([ExpectError(NotFound)], ct);
        }

        [Fact(Skip = NotImplemented)]
        public Task PayNow_Fails_WithNotFound_ForUnknownOrder() =>
            api.Given()
                .When(PayNow(customerId, orderId, paymentId))
                .Then([ExpectError(NotFound)], ct);
    }

    public class GettingCustomerOrders(OrdersApi api): OrdersApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public Task GetCustomerOrders_Succeeds_WithTheNewestOrderFirst()
        {
            var secondCartId = ShoppingCartId.Of(customerId, 2);

            return api.Given(
                    completedOrder,
                    time.Passes(TimeSpan.FromMinutes(1)),
                    Publish(CheckedOut(customerId, secondCartId)))
                .When(GetOrders(customerId))
                .Then([
                    ExpectResponse(OK, Body(new[]
                    {
                        new { orderId = OrderId.DerivedFrom(secondCartId.Value).Value, progress = "AwaitingPayment" },
                        new { orderId = orderId.Value, progress = "Completed" }
                    }))
                ], ct);
        }

        [Fact(Skip = NotImplemented)]
        public Task GetCustomerOrders_Succeeds_WithNoOrders_ForCustomerWhoNeverCheckedOut() =>
            api.Given()
                .When(GetOrders(customerId))
                .Then([ExpectResponse(OK, Body(Array.Empty<object>()))], ct);
    }

    public class GettingOrderStatus(OrdersApi api): OrdersApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public Task GetOrderStatus_Succeeds_WithOutOfStockAndOnlyCancel_WhenAProductIsOutOfStock() =>
            api.Given(WarehouseIsOutOf(shoes.ProductId), Publish(CheckedOut(customerId, cartId)))
                .When(GetOrderStatus(customerId, orderId))
                .Then([
                    ExpectResponse(OK, Body(new { progress = "OutOfStock", actions = new[] { "CancelOrder" } }))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetOrderStatus_Succeeds_WithPayNowAndCancel_ForUnpaidOrder() =>
            api.Given(placedOrder)
                .When(GetOrderStatus(customerId, orderId))
                .Then([
                    ExpectResponse(OK, Body(new
                    {
                        progress = "AwaitingPayment",
                        paymentId = paymentId.Value,
                        actions = new[] { "PayNow", "CancelOrder" }
                    }))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetOrderStatus_Succeeds_WithPayNowStill_AfterTheProviderFailedToOpenTheSession() =>
            api.Given(placedOrder, ProviderIsUnreachableFor(paymentId), Attempt(PayNow(customerId, orderId, paymentId)))
                .When(GetOrderStatus(customerId, orderId))
                .Then([ExpectResponse(OK, Body(new { actions = new[] { "PayNow", "CancelOrder" } }))], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetOrderStatus_Succeeds_WithANewPaymentToPay_AfterRetryingAFailedPayment() =>
            api.Given(orderWithFailedPayment, RetryOrderPayment(customerId, orderId))
                .When(GetOrderStatus(customerId, orderId))
                .Then([
                    ExpectResponse(OK, Body(new
                    {
                        progress = "AwaitingPayment",
                        paymentId = retriedPaymentId.Value,
                        actions = new[] { "PayNow", "CancelOrder" }
                    }))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetOrderStatus_Succeeds_WithTheCarrierAndNoActions_ForCompletedOrder() =>
            api.Given(completedOrder)
                .When(GetOrderStatus(customerId, orderId))
                .Then([
                    ExpectResponse(OK, Body(new
                    {
                        progress = "Completed",
                        carrier = Carrier,
                        trackingNumber = TrackingNumber,
                        actions = Array.Empty<string>()
                    }))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetOrderStatus_Succeeds_WithTheVersionOfTheStatusAsETag() =>
            api.Given(placedOrder)
                .When(GetOrderStatus(customerId, orderId))
                .Then([ExpectResponse(OK, ETag(WeakETag(1)))], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetOrderStatus_Succeeds_WithTheNewerStatus_ForAClientThatSawAnOlderOne() =>
            api.Given(placedOrder)
                .When(GetOrderStatus(customerId, orderId, WeakETag(0)))
                .Then([ExpectResponse(OK, ETag(WeakETag(1)), Body(new { progress = "AwaitingPayment" }))], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetOrderStatus_AnswersNotModified_WhenNothingNewerArrivesBeforeTheDeadline() =>
            api.Given(placedOrder)
                .When(GetOrderStatus(customerId, orderId, WeakETag(1)))
                .Then([ExpectResponse(NotModified, ETag(WeakETag(1)))], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetOrderStatus_Fails_WithNotFound_ForUnknownOrder() =>
            api.Given()
                .When(GetOrderStatus(customerId, orderId))
                .Then([ExpectError(NotFound)], ct);

        [Fact(Skip = NotImplemented)]
        public Task GetOrderStatus_Fails_WithNotFound_ForAnotherCustomersOrder()
        {
            var otherCustomerId = Guid.NewGuid();
            var otherCartId = ShoppingCartId.Of(otherCustomerId, 1);

            return api.Given(Publish(CheckedOut(otherCustomerId, otherCartId)))
                .When(GetOrderStatus(customerId, OrderId.DerivedFrom(otherCartId.Value)))
                .Then([ExpectError(NotFound)], ct);
        }
    }

    private ShoppingCartCheckedOut CheckedOut(Guid customerId, ShoppingCartId cartId) =>
        new(
            cartId.Value,
            customerId,
            [new ShoppingCartCheckedOut.PricedProductItem(shoes, UnitPrice)],
            totalPrice,
            time.Now);

    public class OrderPages: OrdersApiTests
    {
        private readonly string order;

        public OrderPages(OrdersApi api) : base(api) =>
            order = $"/shop/customers/{customerId}/orders/{orderId.Tail}";

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageSaysTheOrderIsBeingPlacedAndKeepsCheckingWhileItHasNoStatus() =>
            api.Given()
                .When(OrderPage(customerId, orderId))
                .Then([
                    ExpectResponse(OK, HtmlContaining(
                        "Your order is being placed",
                        "hx-trigger=\"every 1s\"",
                        "<noscript><meta http-equiv=\"refresh\" content=\"1\"></noscript>"))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageOfAnOpenOrderKeepsCheckingForNewsNewerThanWhatItShows() =>
            api.Given(placedOrder)
                .When(OrderPage(customerId, orderId))
                .Then([
                    ExpectResponse(OK, HtmlContaining(
                        $"hx-get=\"{order}\"",
                        "hx-trigger=\"every 1s\"",
                        "If-None-Match",
                        "W/\\&quot;1\\&quot;"))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageShowsTheCustomersOrdersAndPaymentsIdsToCopy() =>
            api.Given(placedOrder)
                .When(OrderPage(customerId, orderId))
                .Then([
                    ExpectResponse(OK, HtmlContaining(
                        $"data-copy=\"{customerId}\"",
                        $"data-copy=\"{orderId.Value}\"",
                        $"data-copy=\"{paymentId.Value}\""))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageShowsTheIdsOfTheOrderWhileItIsBeingPlaced() =>
            api.Given()
                .When(OrderPage(customerId, orderId))
                .Then([
                    ExpectResponse(OK, HtmlContaining($"data-copy=\"{customerId}\"", $"data-copy=\"{orderId.Value}\""))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageOfACompletedOrderStopsChecking() =>
            api.Given(completedOrder)
                .When(OrderPage(customerId, orderId))
                .Then([ExpectResponse(OK, HtmlNotContaining("hx-trigger"))], ct);

        [Fact(Skip = NotImplemented)]
        public Task ACheckForNewsAfterTheOrderChangedAnswersTheNewStatusAlone() =>
            api.Given(placedOrder)
                .When(OrderPageNewerThan(customerId, orderId, WeakETag(0)))
                .Then([
                    ExpectResponse(OK, HtmlContaining("Awaiting payment", "Pay now"), HtmlNotContaining("<html"))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task ACheckForNewsWhenNothingChangedAnswersNotModified() =>
            api.Given(placedOrder)
                .When(OrderPageNewerThan(customerId, orderId, WeakETag(1)))
                .Then([ExpectResponse(NotModified)], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageOfAPlacedOrderOffersPayNowAndCancel() =>
            api.Given(placedOrder)
                .When(OrderPage(customerId, orderId))
                .Then([
                    ExpectResponse(OK,
                        HtmlContaining(
                            $"action=\"/customers/{customerId}/orders/{orderId.Tail}/payments/{paymentId.Tail}/checkout-session\"",
                            $"action=\"{order}/cancel\""),
                        HtmlNotContaining("Your order is being placed"))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageOfAnotherCustomersOrderIsNotFound() =>
            api.Given(placedOrder)
                .When(OrderPage(Guid.NewGuid(), orderId))
                .Then([ExpectResponse(NotFound)], ct);

        [Fact(Skip = NotImplemented)]
        public Task CancellingOnTheOrderPageReturnsToIt() =>
            api.Given(placedOrder)
                .When(CancelOrderOnPage(customerId, orderId))
                .Then([ExpectResponse(Found, RedirectsTo(order))], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageOfACanceledOrderOffersNoPayment() =>
            api.Given(placedOrder, CancelOrderOnPage(customerId, orderId))
                .When(OrderPage(customerId, orderId))
                .Then([ExpectResponse(OK, HtmlContaining("Canceled"), HtmlNotContaining("Pay now"))], ct);

        [Fact(Skip = NotImplemented)]
        public Task RetryingAFailedPaymentOnTheOrderPageReturnsToIt() =>
            api.Given(orderWithFailedPayment)
                .When(RetryOrderPaymentOnPage(customerId, orderId))
                .Then([ExpectResponse(Found, RedirectsTo(order))], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageOfAnOrderOutOfStockSaysSoAndOffersOnlyToCancel() =>
            api.Given(WarehouseIsOutOf(shoes.ProductId), Publish(CheckedOut(customerId, cartId)))
                .When(OrderPage(customerId, orderId))
                .Then([
                    ExpectResponse(OK,
                        HtmlContaining("Out of stock", "can't send", "Cancel order"),
                        HtmlNotContaining("Pay now"))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageOfACompletedOrderShowsItsCarrier() =>
            api.Given(completedOrder)
                .When(OrderPage(customerId, orderId))
                .Then([ExpectResponse(OK, HtmlContaining("Completed", Carrier))], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrdersPageLinksEachOrderWithItsProgress() =>
            api.Given(completedOrder)
                .When(OrdersPage(customerId))
                .Then([ExpectResponse(OK, HtmlContaining("Completed", $"href=\"{order}\""))], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrdersPageNamesEachOrderByTheCustomersOrderNumber() =>
            api.Given(completedOrder)
                .When(OrdersPage(customerId))
                .Then([
                    ExpectResponse(OK, HtmlContaining("Order #1"), HtmlNotContaining($">{orderId.Tail}<"))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task TheOrderPageNamesTheOrderByTheCustomersOrderNumber() =>
            api.Given(completedOrder)
                .When(OrderPage(customerId, orderId))
                .Then([
                    ExpectResponse(OK, HtmlContaining("Order #1"), HtmlNotContaining($"Order {orderId.Tail}"))
                ], ct);
    }

    public class OrderGauges(OrdersApi api): OrdersApiTests(api)
    {
        [Fact(Skip = NeedsOgooreckCheck)]
        public Task APlacedOrderCountsAsInProgress() =>
            api.Given(placedOrder)
                .When(GetOrderStatus(customerId, orderId))
                .Then([ExpectGaugeAtLeast("ecommerce.orders.in.progress", 1)], ct);

        [Fact(Skip = NeedsOgooreckCheck)]
        public Task AnOrderWithAFailedPaymentCountsAsAwaitingPayment() =>
            api.Given(orderWithFailedPayment)
                .When(GetOrderStatus(customerId, orderId))
                .Then([ExpectGaugeAtLeast("ecommerce.orders.awaiting.payment", 1)], ct);

        private static Expectation ExpectGaugeAtLeast(string name, double value) =>
            throw new NotImplementedException(
                $"Ogooreck checks how much a metric grows during the When step, not that gauge {name} is at least {value}");
    }
}
