using Core.Marten.Subscriptions.Faults;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Orders.Messaging;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Orders.Api.Tests.CustomerOrders.OrderRequests;

namespace Orders.Api.Tests.CustomerOrders;

public abstract class OrdersApiTests
{
    private const double UnitPrice = 100;

    private readonly OrdersApi api;
    private readonly Time time = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly ShoppingCartCheckedOut.ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly double totalPrice;
    private readonly ShoppingCartId cartId;
    private readonly OrderId orderId;
    private readonly PaymentId paymentId;
    private readonly PaymentId retriedPaymentId;

    private readonly TestStep[] placedOrder;
    private readonly TestStep[] orderWithFailedPayment;

    private OrdersApiTests(OrdersApi api)
    {
        this.api = api;
        totalPrice = shoes.Quantity * UnitPrice;
        cartId = ShoppingCartId.Of(customerId, 1);
        orderId = OrderId.DerivedFrom(cartId.Value);
        paymentId = PaymentId.DerivedFrom(orderId.Value);
        retriedPaymentId = PaymentId.DerivedFrom(orderId.Value, 2);

        placedOrder = [Publish(CheckedOut(customerId, cartId))];
        orderWithFailedPayment = Scenario(placedOrder,
            Publish(new PaymentFailed(orderId.Value, paymentId.Value, time.Now)));
    }

    public class CancellingOrder(OrdersApi api): OrdersApiTests(api)
    {
        [Fact]
        public Task CancelOrder_Fails_WithNotFound_ForUnknownOrder() =>
            api.Given()
                .When(CancelOrder(customerId, orderId))
                .Then([ExpectError(NotFound)], ct);
    }

    public class ReceivingMessages(OrdersApi api): OrdersApiTests(api)
    {
        [Fact]
        public Task CustomerCommandsArrivingOnTheBusAreIgnored_BecauseOnlyTheCustomerSendsThem() =>
            api.Given(orderWithFailedPayment)
                .When(Publish(
                    new Messaging.RetryOrderPayment(orderId.Value, null),
                    new Messaging.CancelOrder(orderId.Value, CancellationReason.Requested, null)))
                .Then([ExpectNothingAppended()], ct);
    }

    public class RetryingOrderPayment(OrdersApi api): OrdersApiTests(api)
    {
        [Fact]
        public Task RetryOrderPayment_Succeeds_WithANewPaymentToAuthorize_AfterThePaymentFailed() =>
            api.Given(orderWithFailedPayment)
                .When(RetryOrderPayment(customerId, orderId))
                .Then([
                    ExpectResponse(Accepted),
                    ExpectPublished(new AuthorizePayment(retriedPaymentId.Value, orderId.Value, totalPrice, null, null))
                ], ct);

        [Fact]
        public Task RetryOrderPayment_Succeeds_WithAcceptedButChangesNothing_ForPendingPayment() =>
            api.Given(placedOrder)
                .When(RetryOrderPayment(customerId, orderId))
                .Then([ExpectResponse(Accepted), ExpectNothingPublished()], ct);

        [Fact]
        public Task RetryOrderPayment_Fails_WithNotFound_ForUnknownOrder() =>
            api.Given()
                .When(RetryOrderPayment(customerId, orderId))
                .Then([ExpectError(NotFound)], ct);
    }

    public class GettingCustomerOrders(OrdersApi api): OrdersApiTests(api)
    {
        [Fact]
        public Task GetCustomerOrders_Succeeds_WithNoOrders_ForCustomerWhoNeverCheckedOut() =>
            api.Given()
                .When(GetOrders(customerId))
                .Then([ExpectResponse(OK, Body(Array.Empty<object>()))], ct);
    }

    public class GettingOrderStatus(OrdersApi api): OrdersApiTests(api)
    {
        [Fact]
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

        [Fact]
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

        [Fact]
        public Task GetOrderStatus_Succeeds_WithThePlacingTimeInUtcWithZ() =>
            api.Given(placedOrder)
                .When(GetOrderStatus(customerId, orderId))
                .Then([
                    ExpectResponse(OK, Satisfying(async response =>
                        (await response.Content.ReadAsStringAsync(ct)).ShouldMatch("\"placedAt\":\"[^\"]+Z\"")))
                ], ct);

        [Fact]
        public Task GetOrderStatus_Succeeds_WithTheVersionOfTheStatusAsETag() =>
            api.Given(placedOrder)
                .When(GetOrderStatus(customerId, orderId))
                .Then([ExpectResponse(OK, ETag(WeakETag(1)))], ct);

        [Fact]
        public Task GetOrderStatus_Succeeds_WithTheNewerStatus_ForAClientThatSawAnOlderOne() =>
            api.Given(placedOrder)
                .When(GetOrderStatus(customerId, orderId, WeakETag(0)))
                .Then([ExpectResponse(OK, ETag(WeakETag(1)), Body(new { progress = "AwaitingPayment" }))], ct);

        [Fact]
        public Task GetOrderStatus_AnswersNotModified_WhenNothingNewerArrivesBeforeTheDeadline() =>
            api.Given(placedOrder)
                .When(GetOrderStatus(customerId, orderId, WeakETag(1)))
                .Then([ExpectResponse(NotModified, ETag(WeakETag(1)))], ct);

        [Fact]
        public async Task GetOrderStatus_Fails_WithServiceUnavailableAndRetryAfter_WhileThePlacedOrdersStatusIsBehind()
        {
            await using var app = OrdersApi.NotWaitingFor("order-statuses");
            var anotherCustomer = Guid.NewGuid();
            var slowView = new SubscriptionFaults.SlowWrite(
                new SubscriptionFaults.EventMatch("order-statuses", typeof(OrderEvent.OrderPlaced), null),
                TimeSpan.FromMinutes(1));

            try
            {
                await app.Given(
                        Action(_ =>
                        {
                            app.Services.GetRequiredService<SubscriptionFaults>().SwitchOn(slowView);
                            return Task.CompletedTask;
                        }),
                        Publish(CheckedOut(anotherCustomer, ShoppingCartId.Of(anotherCustomer, 1))),
                        Publish(CheckedOut(customerId, cartId)))
                    .When(GetOrderStatus(customerId, orderId))
                    .Then([ExpectResponse(ServiceUnavailable, Headers(("Retry-After", "1")))], ct);
            }
            finally
            {
                app.Services.GetRequiredService<SubscriptionFaults>().SwitchOff(slowView);
            }
        }

        [Fact]
        public Task GetOrderStatus_Fails_WithNotFound_ForUnknownOrder() =>
            api.Given()
                .When(GetOrderStatus(customerId, orderId))
                .Then([ExpectError(NotFound)], ct);

        [Fact]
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

        [Fact]
        public Task TheOrderPageSaysTheOrderIsBeingPlacedAndKeepsCheckingWhileItHasNoStatus() =>
            api.Given()
                .When(OrderPage(customerId, orderId))
                .Then([
                    ExpectResponse(OK, HtmlContaining(
                        "Your order is being placed",
                        "hx-trigger=\"every 1s\"",
                        "<noscript><meta http-equiv=\"refresh\" content=\"1\"></noscript>"))
                ], ct);

        [Fact]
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

        [Fact]
        public Task TheOrderPageShowsTheCustomersOrdersAndPaymentsIdsToCopy() =>
            api.Given(placedOrder)
                .When(OrderPage(customerId, orderId))
                .Then([
                    ExpectResponse(OK, HtmlContaining(
                        $"data-copy=\"{customerId}\"",
                        $"data-copy=\"{orderId.Value}\"",
                        $"data-copy=\"{paymentId.Value}\""))
                ], ct);

        [Fact]
        public Task TheOrderPageShowsTheIdsOfTheOrderWhileItIsBeingPlaced() =>
            api.Given()
                .When(OrderPage(customerId, orderId))
                .Then([
                    ExpectResponse(OK, HtmlContaining($"data-copy=\"{customerId}\"", $"data-copy=\"{orderId.Value}\""))
                ], ct);

        [Fact]
        public Task ACheckForNewsAfterTheOrderChangedAnswersTheNewStatusAlone() =>
            api.Given(placedOrder)
                .When(OrderPageNewerThan(customerId, orderId, WeakETag(0)))
                .Then([
                    ExpectResponse(OK, HtmlContaining("Awaiting payment", "Pay now"), HtmlNotContaining("<html"))
                ], ct);

        [Fact]
        public Task ACheckForNewsWhenNothingChangedAnswersNotModified() =>
            api.Given(placedOrder)
                .When(OrderPageNewerThan(customerId, orderId, WeakETag(1)))
                .Then([ExpectResponse(NotModified)], ct);

        [Fact]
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

        [Fact]
        public Task TheOrderPageOfAnotherCustomersOrderIsNotFound() =>
            api.Given(placedOrder)
                .When(OrderPage(Guid.NewGuid(), orderId))
                .Then([ExpectResponse(NotFound)], ct);

        [Fact]
        public Task CancellingOnTheOrderPageReturnsToIt() =>
            api.Given(placedOrder)
                .When(CancelOrderOnPage(customerId, orderId))
                .Then([ExpectResponse(Found, RedirectsTo(order))], ct);

        [Fact]
        public Task TheOrderPageOfACanceledOrderOffersNoPayment() =>
            api.Given(placedOrder, CancelOrderOnPage(customerId, orderId))
                .When(OrderPage(customerId, orderId))
                .Then([ExpectResponse(OK, HtmlContaining("Canceled"), HtmlNotContaining("Pay now"))], ct);

        [Fact]
        public Task RetryingAFailedPaymentOnTheOrderPageReturnsToIt() =>
            api.Given(orderWithFailedPayment)
                .When(RetryOrderPaymentOnPage(customerId, orderId))
                .Then([ExpectResponse(Found, RedirectsTo(order))], ct);
    }

    public class OrderGauges(OrdersApi api): OrdersApiTests(api)
    {
        [Fact]
        public Task APlacedOrderCountsAsInProgress() =>
            api.Given(placedOrder)
                .When(Publish(CheckedOut(customerId, ShoppingCartId.Of(customerId, 2))))
                .Then([ExpectMetric("ecommerce.orders.in.progress", new Dictionary<string, string>(), 1)], ct);

        [Fact]
        public Task AnOrderWithAFailedPaymentCountsAsAwaitingPayment() =>
            api.Given(placedOrder)
                .When(Publish(new PaymentFailed(orderId.Value, paymentId.Value, time.Now)))
                .Then([ExpectMetric("ecommerce.orders.awaiting.payment", new Dictionary<string, string>(), 1)], ct);
    }
}
