using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Purchase.OrderRequests;
using static Ogooreck.API.ApiSpecification;
using CartMessages = Carts.Messaging;
using OrderMessages = Orders.Messaging;
using OrderRequests = ECommerce.Tests.Purchase.OrderRequests;
using ShoppingCartRequests = ECommerce.Tests.Purchase.ShoppingCartRequests;

namespace ECommerce.Tests.Workshop;

public class IdempotencyScenarioTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    private static readonly TimeSpan PaymentValidity = TimeSpan.FromHours(24);
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Chloe = Customer("idempotency", "Chloe");

    private TestStep WorkshopRuns => TheWorkshopRuns("idempotency");

    [Fact]
    public async Task ARepeatedAuthorizationRecord_AppendsNothing()
    {
        var purchase = AnotherCustomersPurchase();

        await Payments.Given([WorkshopRuns, .. WaitingForThePayment(purchase)])
            .When(PayOnTheCheckoutPage(purchase.PaymentId))
            .Then([], Ct);
        var recorded = PublishedFor<OrderMessages.RecordOrderPaymentAuthorization>(purchase);

        await Orders.Given()
            .When(Publish(recorded))
            .Then([ExpectNothingAppended()], Ct);

        CommandsHandled(purchase.OrderStream, "RecordOrderPaymentAuthorization")
            .ShouldBe([("2", "4"), ("4", "4")], "versions before and after of each RecordOrderPaymentAuthorization");
    }

    [Fact]
    public async Task PayNowTwice_OpensOneCheckoutSession()
    {
        var purchase = AnotherCustomersPurchase();
        Uri? firstSession = null;

        await Orders.Given([WorkshopRuns, .. CheckedOut(purchase)])
            .When(PayNow(purchase))
            .Then([ExpectResponse(SeeOther, Satisfying(response => firstSession = response.Headers.Location))],
                Ct);

        await Orders.Given()
            .When(PayNow(purchase))
            .Then([ExpectResponse(SeeOther, Satisfying(response => response.Headers.Location.ShouldBe(firstSession)))],
                Ct);
    }

    [Fact]
    public async Task CancelingAConfirmedOrder_Answers202AndAppendsNothing()
    {
        var purchase = AnotherCustomersPurchase();

        await Orders.Given([WorkshopRuns, .. Paid(purchase)])
            .When(CancelOrder(purchase.CustomerId, purchase.OrderId))
            .Then([ExpectResponse(Accepted), ExpectNothingAppended()], Ct);

        (await EventsOf(purchase, "OrderConfirmed")).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ALateFailureForAnOldPayment_AppendsNothing()
    {
        var purchase = AnotherCustomersPurchase();

        await Orders.Given([
                WorkshopRuns, .. CheckedOut(purchase), Time.Passes(PaymentValidity),
                On(Orders, RetryOrderPayment(purchase.CustomerId, purchase.OrderId)),
                On(Orders, OrderRequests.PayNow(purchase.CustomerId, purchase.OrderId, purchase.RetriedPaymentId)),
                On(Payments, PayOnTheCheckoutPage(purchase.RetriedPaymentId))
            ])
            .When(Publish(new OrderMessages.PaymentFailed(purchase.OrderId.Value, purchase.PaymentId.Value, Time.Now)))
            .Then([ExpectNothingAppended()], Ct);

        (await EventsOf(purchase, "OrderConfirmed")).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ARepeatedCheckout_PlacesOneOrder()
    {
        var purchase = AnotherCustomersPurchase();

        await Carts.Given([WorkshopRuns, .. Cart(purchase)])
            .When(CheckOut(purchase))
            .Then([], Ct);
        var checkedOut = PublishedFor<CartMessages.ShoppingCartCheckedOut>(purchase);

        await Carts.Given()
            .When(Publish(checkedOut))
            .Then([ExpectNothingAppended()], Ct);

        (await EventsOf(purchase, "OrderPlaced")).Count.ShouldBe(1);
    }

    [Fact]
    public async Task ChloesDuplicatedAuthorization_IsAbsorbed()
    {
        var chloesPurchase = await PurchaseOf(Chloe);

        await Shipments.Given([WorkshopRuns, .. Paid(chloesPurchase)])
            .When(SendPackage(chloesPurchase))
            .Then([], Ct);

        var deliveries = Handlings(chloesPurchase, "PaymentAuthorized", "orders-payments-responses")
            .Select(span => Attribute(span, "messaging.message.id")).ToList();
        deliveries.Count.ShouldBe(2, "deliveries of PaymentAuthorized");
        deliveries[0].ShouldBe(deliveries[1]);
        CommandsHandled(chloesPurchase.OrderStream, "RecordOrderPaymentAuthorization")
            .ShouldBe([("2", "4"), ("4", "4")], ignoreOrder: true);
        (await EventsOf(chloesPurchase, "PaymentCaptured")).Count.ShouldBe(1);
    }

    [Fact]
    public async Task AnotherCustomersAuthorization_ComesOnce()
    {
        var purchase = AnotherCustomersPurchase();

        await Payments.Given([WorkshopRuns, .. WaitingForThePayment(purchase)])
            .When(PayOnTheCheckoutPage(purchase.PaymentId))
            .Then([], Ct);

        Handlings(purchase, "PaymentAuthorized", "orders-payments-responses").Count.ShouldBe(1);
    }

    [Fact]
    public Task AStaleCartCommand_Answers412()
    {
        var purchase = AnotherCustomersPurchase();

        return Carts.Given([WorkshopRuns, .. Cart(purchase)])
            .When(ShoppingCartRequests.CheckOut(purchase.CustomerId, WeakETag(1)))
            .Then([ExpectResponse(PreconditionFailed)], Ct);
    }
}
