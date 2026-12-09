using System.Globalization;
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
using OrderMessages = Orders.Messaging;
using PaymentMessages = Payments.Messaging;
using SandboxPaymentGateway = Payments.Sandbox.SandboxPaymentGateway;
using ShipmentMessages = Shipments.Messaging;

namespace ECommerce.Tests.Purchase;

[Collection(ShopOnKafka.Name)]
public class OrdersAcrossAppsTests: IAsyncDisposable
{
    private const double UnitPrice = DefaultPrices.UnitPrice;
    private static readonly TimeSpan CheckoutSessionLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan AuthorizationValidity = TimeSpan.FromDays(7);
    private static readonly TimeSpan PastEveryDeadline = TimeSpan.FromDays(30);

    private readonly ShopApps shop;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly CartMessages.ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly double totalPrice;
    private readonly OrderMessages.OrderId orderId;
    private readonly PaymentMessages.PaymentId paymentId;
    private readonly ShipmentMessages.ShipmentId shipmentId;
    private readonly string order;

    private readonly TestStep[] placedOrder;
    private readonly TestStep[] orderWithOpenCheckout;
    private readonly TestStep[] paidOrder;
    private readonly TestStep[] completedOrder;

    public OrdersAcrossAppsTests(ECommerceApps apps)
    {
        shop = apps.OnKafka;
        shop.RecordOnlyMessagesAbout(customerId.ToString());

        totalPrice = shoes.Quantity * UnitPrice;
        var cartId = CartMessages.ShoppingCartId.Of(customerId, 1);
        orderId = OrderMessages.OrderId.DerivedFrom(cartId.Value);
        paymentId = PaymentMessages.PaymentId.DerivedFrom(orderId.Value);
        shipmentId = ShipmentMessages.ShipmentId.DerivedFrom(orderId.Value);
        order = $"/shop/customers/{customerId}/orders/{orderId.Tail}";

        placedOrder = CheckedOut(customerId);
        orderWithOpenCheckout = Scenario(placedOrder, On(shop.Orders, PayNow(customerId, orderId, paymentId)));
        paidOrder = Scenario(orderWithOpenCheckout,
            On(shop.Payments, Publish(new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value,
                shop.Time.Now + AuthorizationValidity, null))));
        completedOrder = Scenario(paidOrder, On(shop.Shipments, WarehouseSendsThePackage(shipmentId)));
    }

    public async ValueTask DisposeAsync() =>
        await shop.Payments.Given(shop.Time.Passes(PastEveryDeadline)).When(Action(_ => Task.CompletedTask)).Then([], ct);

    [Fact]
    public async Task PayNow_Succeeds_WithSeeOtherToTheProvidersPage_ForASessionThatTheProviderOpened()
    {
        var orderStatusPage = $"http://localhost{order}";
        var expiresAt = shop.Time.Now + CheckoutSessionLifetime;

        await shop.Orders.Given(placedOrder)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectResponse(SeeOther, RedirectsTo($"/sandbox/checkout/{paymentId.Tail}"))], ct);

        PaymentGateway.CallsFor(paymentId).ShouldBe([
            string.Create(CultureInfo.InvariantCulture,
                $"checkout-session:{totalPrice}:{orderStatusPage}:{orderStatusPage}:{expiresAt:O}")
        ]);
    }

    [Fact]
    public async Task PayNow_Succeeds_WithTheSameSession_WhileItIsOpen()
    {
        await shop.Orders.Given(orderWithOpenCheckout, shop.Time.Passes(CheckoutSessionLifetime - TimeSpan.FromMinutes(1)))
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectResponse(SeeOther)], ct);

        PaymentGateway.CallsFor(paymentId).Count.ShouldBe(1);
    }

    [Fact]
    public async Task PayNow_Succeeds_WithANewSessionForTheSamePayment_OnceTheOpenOneExpired()
    {
        await shop.Orders.Given(orderWithOpenCheckout, shop.Time.Passes(CheckoutSessionLifetime))
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectResponse(SeeOther)], ct);

        PaymentGateway.CallsFor(paymentId).Count.ShouldBe(2);
    }

    [Fact]
    public Task PayNow_Fails_WithConflict_ForPaidPayment() =>
        shop.Orders.Given(paidOrder)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectError(Conflict), ExpectNothingPublished()], ct);

    [Fact]
    public Task PayNow_Fails_WithBadGatewayAndRecordsNothing_WhenTheProviderIsUnreachable() =>
        shop.Orders.Given(placedOrder, ProviderIsUnreachable())
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectError(BadGateway), ExpectNothingPublished()], ct);

    [Fact]
    public Task PayNow_Fails_WithNotFound_ForPaymentOfAnotherOrder()
    {
        var otherCustomerId = Guid.NewGuid();
        var otherPaymentId = PaymentMessages.PaymentId.DerivedFrom(
            OrderMessages.OrderId.DerivedFrom(CartMessages.ShoppingCartId.Of(otherCustomerId, 1).Value).Value);

        return shop.Orders.Given([.. placedOrder, .. CheckedOut(otherCustomerId)])
            .When(PayNow(customerId, orderId, otherPaymentId))
            .Then([ExpectError(NotFound)], ct);
    }

    [Fact]
    public Task PayNow_Fails_WithNotFound_ForUnknownOrder() =>
        shop.Orders.Given()
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectError(NotFound)], ct);

    [Fact]
    public Task CancelOrder_Succeeds_WithAcceptedAndReleasesTheStock_ForUnpaidOrder() =>
        shop.Orders.Given(placedOrder)
            .When(CancelOrder(customerId, orderId))
            .Then([
                ExpectResponse(Accepted),
                ExpectPublished(new OrderMessages.ReleaseStock(shipmentId.Value, null))
            ], ct);

    [Fact]
    public Task CancelOrder_Succeeds_WithAcceptedButChangesNothing_ForCompletedOrder() =>
        shop.Orders.Given(completedOrder)
            .When(CancelOrder(customerId, orderId))
            .Then([ExpectResponse(Accepted), ExpectNothingPublished()], ct);

    [Fact]
    public Task CancelOrder_Succeeds_WithAcceptedButChangesNothing_ForPaidOrderNotSentYet() =>
        shop.Orders.Given(paidOrder)
            .When(CancelOrder(customerId, orderId))
            .Then([ExpectResponse(Accepted), ExpectNothingAppended(), ExpectNothingPublished()], ct);

    [Fact]
    public Task GetCustomerOrders_Succeeds_WithTheNewestOrderFirst()
    {
        var secondOrderId = OrderMessages.OrderId.DerivedFrom(CartMessages.ShoppingCartId.Of(customerId, 2).Value);

        return shop.Orders.Given([
                .. completedOrder,
                shop.Time.Passes(TimeSpan.FromMinutes(1)),
                .. CheckedOut(customerId)
            ])
            .When(GetOrders(customerId))
            .Then([
                ExpectResponse(OK, Body(new object[]
                {
                    new { orderId = secondOrderId.Value, progress = "AwaitingPayment" },
                    new { orderId = orderId.Value, progress = "Completed" }
                }))
            ], ct);
    }

    [Fact]
    public Task GetOrderStatus_Succeeds_WithOutOfStockAndOnlyCancel_WhenAProductIsOutOfStock() =>
        shop.Orders.Given([On(shop.Shipments, WarehouseIsOutOf(shoes.ProductId)), .. placedOrder])
            .When(GetOrderStatus(customerId, orderId))
            .Then([ExpectResponse(OK, Body(new { progress = "OutOfStock", actions = new[] { "CancelOrder" } }))], ct);

    [Fact]
    public Task GetOrderStatus_Succeeds_WithPayNowStill_AfterTheProviderFailedToOpenTheSession() =>
        shop.Orders.Given([
                .. placedOrder,
                ProviderIsUnreachable(),
                On(shop.Orders, Attempt(PayNow(customerId, orderId, paymentId)))
            ])
            .When(GetOrderStatus(customerId, orderId))
            .Then([ExpectResponse(OK, Body(new { actions = new[] { "PayNow", "CancelOrder" } }))], ct);

    [Fact]
    public Task GetOrderStatus_Succeeds_WithTheCarrierAndNoActions_ForCompletedOrder() =>
        shop.Orders.Given(completedOrder)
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

    [Fact]
    public Task TheOrderPageOfACompletedOrderStopsChecking() =>
        shop.Orders.Given(completedOrder)
            .When(OrderPage(customerId, orderId))
            .Then([ExpectResponse(OK, HtmlNotContaining("hx-trigger"))], ct);

    [Fact]
    public Task TheOrderPageOfAnOrderOutOfStockSaysSoAndOffersOnlyToCancel() =>
        shop.Orders.Given([On(shop.Shipments, WarehouseIsOutOf(shoes.ProductId)), .. placedOrder])
            .When(OrderPage(customerId, orderId))
            .Then([
                ExpectResponse(OK,
                    HtmlContaining("Out of stock", "can't send", "Cancel order"),
                    HtmlNotContaining("Pay now"))
            ], ct);

    [Fact]
    public Task TheOrderPageOfACompletedOrderShowsItsCarrier() =>
        shop.Orders.Given(completedOrder)
            .When(OrderPage(customerId, orderId))
            .Then([ExpectResponse(OK, HtmlContaining("Completed", Carrier))], ct);

    [Fact]
    public Task TheOrdersPageLinksEachOrderWithItsProgress() =>
        shop.Orders.Given(completedOrder)
            .When(OrdersPage(customerId))
            .Then([ExpectResponse(OK, HtmlContaining("Completed", $"href=\"{order}\""))], ct);

    [Fact]
    public Task TheOrdersPageNamesEachOrderByTheCustomersOrderNumber() =>
        shop.Orders.Given(completedOrder)
            .When(OrdersPage(customerId))
            .Then([ExpectResponse(OK, HtmlContaining("Order #1"), HtmlNotContaining($">{orderId.Tail}<"))], ct);

    [Fact]
    public Task TheOrderPageNamesTheOrderByTheCustomersOrderNumber() =>
        shop.Orders.Given(completedOrder)
            .When(OrderPage(customerId, orderId))
            .Then([ExpectResponse(OK, HtmlContaining("Order #1"), HtmlNotContaining($"Order {orderId.Tail}"))], ct);

    [Fact]
    public async Task AReplyForAnotherRequesterNeverReachesOrders()
    {
        var invoice = $"urn:ecommerce:invoice:{customerId}";
        var reply = new PaymentMessages.PaymentAuthorized(invoice,
            PaymentMessages.PaymentId.DerivedFrom(invoice).Value, shop.Time.Now);

        await shop.Payments.Given(paidOrder)
            .When(Publish(reply))
            .Then([ExpectPublished(reply)], ct);

        shop.PaymentRepliesReadByOrders.ShouldContain(orderId.Value);
        shop.PaymentRepliesReadByOrders.ShouldNotContain(invoice);
    }

    private SandboxPaymentGateway PaymentGateway =>
        shop.Payments.Services.GetRequiredService<SandboxPaymentGateway>();

    private Expectation ExpectPublished(params object[] expected) =>
        ExpectPublishedIn(shop.Published, expected);

    private Expectation ExpectNothingPublished() =>
        ExpectNothingPublishedIn(shop.Published);

    private TestStep[] CheckedOut(Guid customer) =>
    [
        On(shop.Carts, AddProductItem(customer, shoes.ProductId, shoes.Quantity)),
        On(shop.Carts, CheckOut(customer, WeakETag(1)))
    ];

    private TestStep ProviderIsUnreachable() =>
        On(shop.Payments, SwitchPaymentFault(paymentId, SandboxPaymentGateway.Fault.Unreachable, true));

    private static TestStep On<TProgram>(ApiSpecification<TProgram> api, TestStep step) where TProgram : class =>
        Action(context => api.Given(step).When(Action(_ => Task.CompletedTask)).Then([], context.CancellationToken));
}
