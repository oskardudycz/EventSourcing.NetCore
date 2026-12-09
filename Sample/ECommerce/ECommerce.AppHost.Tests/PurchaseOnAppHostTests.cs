using Ogooreck.API;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.AppHost.SandboxRequests;
using static ECommerce.Tests.Purchase.OrderRequests;
using static ECommerce.Tests.Purchase.ShipmentRequests;
using static ECommerce.Tests.Purchase.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;
using CartMessages = Carts.Messaging;
using OrderMessages = Orders.Messaging;
using PaymentMessages = Payments.Messaging;
using ShipmentMessages = Shipments.Messaging;

namespace ECommerce.Tests.AppHost;

public abstract class PurchaseOnAppHostTests
{
    private readonly AppHostApi gateway;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly CartMessages.ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly OrderMessages.OrderId orderId;
    private readonly PaymentMessages.PaymentId paymentId;
    private readonly ShipmentMessages.ShipmentId shipmentId;

    private readonly TestStep[] cartWithShoes;
    private readonly TestStep[] checkedOutCart;
    private readonly TestStep[] paidOrder;

    protected PurchaseOnAppHostTests(ECommerceAppHost appHost)
    {
        gateway = appHost.Gateway;
        var cartId = CartMessages.ShoppingCartId.Of(customerId, 1);
        orderId = OrderMessages.OrderId.DerivedFrom(cartId.Value);
        paymentId = PaymentMessages.PaymentId.DerivedFrom(orderId.Value);
        shipmentId = ShipmentMessages.ShipmentId.DerivedFrom(orderId.Value);

        cartWithShoes = [AddProductItem(customerId, shoes.ProductId, shoes.Quantity)];
        checkedOutCart = Scenario(cartWithShoes, CheckOut(customerId, WeakETag(1)));
        paidOrder = Scenario(
            checkedOutCart,
            PayNow(customerId, orderId, paymentId),
            PaysOnTheSandboxCheckout(customerId, orderId, paymentId));
    }

    [Fact]
    public Task CheckingOutTheCartPlacesTheOrderAndAsksPaymentsAndShipmentsInOneTrace() =>
        gateway.Given(cartWithShoes)
            .When(CheckOut(customerId, WeakETag(1)))
            .Then([
                ExpectResponse(Accepted),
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
                ExpectCorrelatedTrace()
            ], ct);

    [Fact]
    public Task ACheckedOutOrderWaitsForTheCustomerToPay() =>
        gateway.Given(checkedOutCart)
            .When(Eventually(GetOrderStatus(customerId, orderId)))
            .Then([ExpectResponse(OK, Body(new { progress = "AwaitingPayment" }))], ct);

    [Fact]
    public Task PayingOnTheSandboxCheckoutSendsTheCustomerBackToTheOrderPage() =>
        gateway.Given(checkedOutCart, PayNow(customerId, orderId, paymentId))
            .When(PaysOnTheSandboxCheckout(customerId, orderId, paymentId))
            .Then([
                ExpectResponse(SeeOther, RedirectsTo($"/shop/customers/{customerId}/orders/{orderId.Tail}")),
                ExpectTrace(Span(
                    "handle ConfirmPaymentAuthorization",
                    Span("handle RequestFulfillment")))
            ], ct);

    [Fact]
    public Task AnOrderPaidOnTheSandboxCheckoutIsProcessed() =>
        gateway.Given(paidOrder)
            .When(Eventually(GetOrderStatus(customerId, orderId)))
            .Then([ExpectResponse(OK, Body(new { progress = "Processing" }))], ct);

    [Fact]
    public Task TheWarehouseSendingThePackageChargesTheCustomer() =>
        gateway.Given(paidOrder)
            .When(Eventually(WarehouseSendsThePackageOnTheSandboxPage(shipmentId)))
            .Then([
                ExpectResponse(SeeOther, RedirectsTo(Warehouse)),
                ExpectTrace(Span(
                    "handle ConfirmPackageSent",
                    Span("handle CapturePayment"))),
                ExpectCorrelatedTrace()
            ], ct);

    [Fact]
    public Task TheWarehouseRejectingTheRequestCancelsThePaymentAndReleasesTheStock() =>
        gateway.Given(paidOrder)
            .When(Eventually(WarehouseRejectsTheRequestOnTheSandboxPage(shipmentId)))
            .Then([
                ExpectResponse(SeeOther, RedirectsTo(Warehouse)),
                ExpectTrace(Span(
                    "handle RejectFulfillment",
                    Span("handle CancelPayment"),
                    Span("handle ReleaseStock"))),
                ExpectCorrelatedTrace()
            ], ct);

    [Fact]
    public Task CheckingOutProductsTheWarehouseIsOutOfShowsTheOrderOutOfStock() =>
        gateway.Given([WarehouseIsOutOf(shoes.ProductId), .. checkedOutCart])
            .When(Eventually(GetOrderStatus(customerId, orderId)))
            .Then([ExpectResponse(OK, Body(new { progress = "OutOfStock" }))], ct);

    [Fact]
    public Task TheCustomerCancelingBeforePayingCancelsTheOrder() =>
        gateway.Given(checkedOutCart, CancelOrder(customerId, orderId))
            .When(Eventually(GetOrderStatus(customerId, orderId)))
            .Then([ExpectResponse(OK, Body(new { progress = "Canceled" }))], ct);
}

[Trait("Category", "SkipCI")]
[Collection(AppHostOnKafkaCollection.Name)]
public class PurchaseOnAppHostWithKafkaTests(AppHostOnKafka appHost): PurchaseOnAppHostTests(appHost);

[Trait("Category", "SkipCI")]
[Collection(AppHostOnRabbitMQCollection.Name)]
public class PurchaseOnAppHostWithRabbitMQTests(AppHostOnRabbitMQ appHost): PurchaseOnAppHostTests(appHost);
