using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Purchase.OrderRequests;
using static Ogooreck.API.ApiSpecification;
using OrderRequests = ECommerce.Tests.Purchase.OrderRequests;
using PaymentMessages = Payments.Messaging;
using SandboxPaymentGateway = Payments.Sandbox.SandboxPaymentGateway;

namespace ECommerce.Tests.Workshop;

public class CompensationScenarioTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Jan = Customer("compensation-and-deadlines", "Jan");
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Jo = Customer("compensation-and-deadlines", "Jo");
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Kim = Customer("compensation-and-deadlines", "Kim");
    private static readonly TimeSpan PaymentValidity = TimeSpan.FromHours(24);
    private static readonly TimeSpan TimeToPay = TimeSpan.FromDays(7);
    private static readonly TimeSpan AuthorizationValidity = TimeSpan.FromDays(7);
    private static readonly Guid SoldOut = global::Shipments.Sandbox.DemoProducts.SoldOut().Id;

    private TestStep WorkshopRuns => TheWorkshopRuns("compensation-and-deadlines");

    private SandboxPaymentGateway PaymentGateway => Payments.Services.GetRequiredService<SandboxPaymentGateway>();

    [Fact]
    public Task AnOutOfStockOrder_OffersOnlyToCancelIt()
    {
        var purchase = AnotherCustomersPurchase().Of(SoldOut);

        return Orders.Given([WorkshopRuns, .. WaitingForThePayment(purchase)])
            .When(GetOrderStatus(purchase.CustomerId, purchase.OrderId))
            .Then([ExpectResponse(OK, Body(new { actions = new[] { "CancelOrder" } }))], Ct);
    }

    [Fact]
    public async Task PayingForAnOutOfStockOrder_CancelsTheOrderAndThePayment()
    {
        var purchase = AnotherCustomersPurchase().Of(SoldOut);

        await Payments.Given([WorkshopRuns, .. WaitingForThePayment(purchase)])
            .When(PayOnTheCheckoutPage(purchase.PaymentId))
            .Then([], Ct);

        TypesOf(await StreamOf(purchase.OrderStream)).ShouldBeInOrder("OrderShipmentFailed", "OrderCanceled");
        TypesOf(await StreamOf(purchase.PaymentStream)).ShouldContain("PaymentCanceled");
        PaymentGateway.CallsFor(purchase.PaymentId).ShouldContain("cancel");
        SpansNamed(purchase, "handle CancelPayment").ShouldNotBeEmpty();
    }

    [Fact]
    public async Task AnOutOfStockOrderNobodyPaysFor_IsCanceledWhenThePaymentTimesOutWithNothingToCancel()
    {
        var purchase = AnotherCustomersPurchase().Of(SoldOut);

        await Payments.Given([WorkshopRuns, .. WaitingForThePayment(purchase)])
            .When(Time.Passes(PaymentValidity))
            .Then([], Ct);

        TypesOf(await StreamOf(purchase.OrderStream)).ShouldBeInOrder("OrderShipmentFailed", "OrderCanceled");
        TypesOf(await StreamOf(purchase.PaymentStream)).ShouldNotContain("PaymentCanceled");
        SpansNamed(purchase, "handle CancelPayment").ShouldBeEmpty();
    }

    [Fact]
    public async Task ARejectedPackage_CancelsTheOrderTheHoldAndTheStock()
    {
        var purchase = AnotherCustomersPurchase();

        await Shipments.Given([WorkshopRuns, .. Paid(purchase)])
            .When(RejectPackage(purchase))
            .Then([], Ct);

        var order = await StreamOf(purchase.OrderStream);
        TypesOf(order).ShouldBeInOrder("OrderShipmentFailed", "OrderCanceled");
        Field(DataOf(order, "OrderCanceled"), "paymentStatus").ShouldBe("Authorized");
        Field(DataOf(order, "OrderCanceled"), "shipmentStatus").ShouldBe("Reserved");
        SpansNamed(purchase, "handle CancelPayment").ShouldNotBeEmpty();
        SpansNamed(purchase, "handle ReleaseStock").ShouldNotBeEmpty();
        TypesOf(await StreamOf(purchase.ShipmentStream))[^1].ShouldBe("StockReleased");
    }

    [Fact]
    public async Task JansFirstCapture_IsRefusedAndTheOrderWaitsForHimToPayAgain()
    {
        var jansPurchase = await PurchaseOf(Jan);

        await Shipments.Given([WorkshopRuns, .. Paid(jansPurchase)])
            .When(SendPackage(jansPurchase))
            .Then([
                ExpectMetric("eventdriven.event.appending.count",
                    new Dictionary<string, string> { ["eventdriven.event.type"] = "PaymentCaptureFailed" }, 1)
            ], Ct);

        TypesOf(await StreamOf(jansPurchase.PaymentStream)).ShouldContain("PaymentCaptureFailed");
        var order = await StreamOf(jansPurchase.OrderStream);
        TypesOf(order).ShouldContain("OrderPaymentFailed");
        Field(DataOf(order, "OrderPaymentFailed"), "dueAt").ShouldNotBeNullOrWhiteSpace();
        await Apps.Grafana.ExpectAlertRuleFiring("Capture failed", Ct);
    }

    [Fact]
    public async Task JansOrder_CompletesWhenHePaysAgain()
    {
        var jansPurchase = await PurchaseOf(Jan);

        await Payments.Given([
                WorkshopRuns, .. Paid(jansPurchase), On(Shipments, SendPackage(jansPurchase)),
                On(Orders, RetryOrderPayment(jansPurchase.CustomerId, jansPurchase.OrderId)),
                On(Orders,
                    OrderRequests.PayNow(jansPurchase.CustomerId, jansPurchase.OrderId, jansPurchase.RetriedPaymentId))
            ])
            .When(PayOnTheCheckoutPage(jansPurchase.RetriedPaymentId))
            .Then([], Ct);

        TypesOf(await StreamOf(jansPurchase.RetriedPaymentId.Value)).ShouldContain("PaymentCaptured");
        (await EventsOf(jansPurchase, "OrderCompleted")).Count.ShouldBe(1);
    }

    [Fact]
    public async Task JosUnpaidOrder_IsClosedAndMoneyLostFiresForIt()
    {
        var josPurchase = await PurchaseOf(Jo);

        await Orders.Given([WorkshopRuns, .. Paid(josPurchase), On(Shipments, SendPackage(josPurchase))])
            .When(Time.Passes(TimeToPay))
            .Then([
                ExpectMetric("eventdriven.event.appending.count",
                    new Dictionary<string, string> { ["eventdriven.event.type"] = "OrderClosedUnpaid" }, 1)
            ], Ct);

        (await EventsOf(josPurchase, "OrderClosedUnpaid")).Count.ShouldBe(1);
        await Apps.Grafana.ExpectAlertRuleFiring("Money lost", Ct);
    }

    [Fact]
    public async Task KimsUndecidedPackage_EndsInTheExpiry()
    {
        var kimsPurchase = await PurchaseOf(Kim);

        await Payments.Given([WorkshopRuns, .. Paid(kimsPurchase)])
            .When(Time.Passes(AuthorizationValidity))
            .Then([], Ct);

        var payment = await StreamOf(kimsPurchase.PaymentStream);
        var order = await StreamOf(kimsPurchase.OrderStream);
        TypesOf(payment).ShouldContain("PaymentAuthorizationExpired");
        TypesOf(order)[^1].ShouldBe("OrderCanceled");
        Field(DataOf(order, "OrderCanceled"), "reason").ShouldNotBeNullOrWhiteSpace();
        Field(DataOf(payment, "PaymentAuthorized"), "captureBefore").ShouldNotBeNullOrWhiteSpace();
        TypesOf(await StreamOf(kimsPurchase.ShipmentStream))[^1].ShouldBe("StockReleased");
        var expiry = SpansNamed(kimsPurchase, "handle ExpirePaymentAuthorization");
        expiry.ShouldNotBeEmpty();
        expiry[0].TraceId.ShouldBe(SpansNamed(kimsPurchase, "handle ConfirmPaymentAuthorization")[0].TraceId);
    }

    [Fact]
    public async Task ARepeatedExpiry_AppendsNothing()
    {
        var kimsPurchase = await PurchaseOf(Kim);

        await Payments.Given([WorkshopRuns, .. Paid(kimsPurchase), Time.Passes(AuthorizationValidity)])
            .When(Publish(new PaymentMessages.ExpirePaymentAuthorization(kimsPurchase.PaymentId.Value, Time.Now)))
            .Then([ExpectNothingAppended()], Ct);
    }

    [Fact]
    public Task AnEarlyExpiry_AppendsNothing()
    {
        var early = AnotherCustomersPurchase();

        return Payments.Given([WorkshopRuns, .. Paid(early)])
            .When(Publish(new PaymentMessages.ExpirePaymentAuthorization(early.PaymentId.Value, Time.Now)))
            .Then([ExpectNothingAppended()], Ct);
    }

    [Fact]
    public async Task OtherCustomersCaptures_SucceedInTheSameScenario()
    {
        var purchase = AnotherCustomersPurchase();

        await Payments.Given([WorkshopRuns, .. Completed(purchase)])
            .When(Time.Passes(TimeSpan.FromMinutes(1)))
            .Then([], Ct);

        (await EventsOf(purchase, "PaymentCaptured")).Count.ShouldBe(1);
    }
}
