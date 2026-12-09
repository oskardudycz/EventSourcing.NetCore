using Core.Messaging.Faults;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static ECommerce.Tests.Purchase.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;
using CartMessages = Carts.Messaging;
using OrderMessages = Orders.Messaging;
using OrderRequests = ECommerce.Tests.Purchase.OrderRequests;
using PaymentMessages = Payments.Messaging;
using ShoppingCartRequests = ECommerce.Tests.Purchase.ShoppingCartRequests;

namespace ECommerce.Tests.Workshop;

public class TestDrivenInstrumentationExerciseTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    private static readonly TimeSpan AuthorizationValidity = TimeSpan.FromDays(7);

    private readonly Guid customerId = Guid.NewGuid();
    private readonly List<MessageFaults.Fault> switchedOn = [];

    public override async ValueTask DisposeAsync()
    {
        foreach (var fault in switchedOn)
            Shop.Faults.SwitchOff(fault);
        await base.DisposeAsync();
    }

    [Fact(Skip = "TODO: needs On(otherApp, step) from Ogooreck 1.6.4, so the steps on the other apps run in the same test run")]
    public async Task WithoutTraceparent_TheFullTraceTreeFailsWhileTheCorrelatedTraceAndCausationChecksPass()
    {
        var now = Time.Now;
        var orderId = OrderOf(customerId);
        var paymentId = PaymentMessages.PaymentId.DerivedFrom(orderId.Value);

        await Payments.Given([.. OrderWithOpenCheckout(customerId), TheTraceparentIsRemovedFromThePaymentAnswersOf(customerId)])
            .When(ProviderConfirms(paymentId, now))
            .Then([
                ExpectCorrelatedTrace(),
                ExpectCausation(Appended(
                    new PaymentMessages.PaymentEvent.PaymentAuthorized(paymentId.Value, now, now + AuthorizationValidity),
                    PublishedIn(Shop.ProducedToKafka,
                        new PaymentMessages.PaymentAuthorized(orderId.Value, paymentId.Value, now),
                        SentIn(Shop.ProducedToKafka, new OrderMessages.RecordOrderPaymentAuthorization(orderId.Value, paymentId.Value, now)))))
            ], Ct);

        var anotherCustomerId = Guid.NewGuid();
        var anotherPaymentId = PaymentMessages.PaymentId.DerivedFrom(OrderOf(anotherCustomerId).Value);
        var failure = await Should.ThrowAsync<Exception>(() =>
            Payments.Given([.. OrderWithOpenCheckout(anotherCustomerId), TheTraceparentIsRemovedFromThePaymentAnswersOf(anotherCustomerId)])
                .When(ProviderConfirms(anotherPaymentId, Time.Now))
                .Then([ExpectTrace(TheFullTraceTree())], Ct));
        failure.Message.ShouldContain("handle RequestFulfillment");
    }

    [Fact(Skip = "TODO: needs On(otherApp, step) from Ogooreck 1.6.4, so the steps on the other apps run in the same test run")]
    public Task TheTestStep_RemovesTheTraceparentOnlyFromThePurchaseOfTheTest()
    {
        var anotherCustomerId = Guid.NewGuid();
        var anotherPaymentId = PaymentMessages.PaymentId.DerivedFrom(OrderOf(anotherCustomerId).Value);

        return Payments.Given([TheTraceparentIsRemovedFromThePaymentAnswersOf(customerId), .. OrderWithOpenCheckout(anotherCustomerId)])
            .When(ProviderConfirms(anotherPaymentId, Time.Now))
            .Then([ExpectTrace(TheFullTraceTree()), ExpectCorrelatedTrace()], Ct);
    }

    [Fact(Skip = "TODO: needs On(otherApp, step) from Ogooreck 1.6.4, so the steps on the other apps run in the same test run")]
    public Task WithTheTraceparent_TheFullTraceTreeAndTheCorrelatedTraceChecksPass()
    {
        var paymentId = PaymentMessages.PaymentId.DerivedFrom(OrderOf(customerId).Value);

        return Payments.Given(OrderWithOpenCheckout(customerId))
            .When(ProviderConfirms(paymentId, Time.Now))
            .Then([ExpectTrace(TheFullTraceTree()), ExpectCorrelatedTrace()], Ct);
    }

    private static ExpectedSpan TheFullTraceTree() =>
        Span("POST /customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session",
            Span("handle ConfirmPaymentAuthorization", Span("handle RequestFulfillment")));

    private TestStep[] OrderWithOpenCheckout(Guid customer)
    {
        var orderId = OrderOf(customer);

        return
        [
            On(Carts, AddProductItem(customer, Guid.NewGuid(), 1)),
            On(Carts, ShoppingCartRequests.CheckOut(customer, WeakETag(1))),
            On(Orders, OrderRequests.PayNow(customer, orderId, PaymentMessages.PaymentId.DerivedFrom(orderId.Value)))
        ];
    }

    private static TestStep ProviderConfirms(PaymentMessages.PaymentId paymentId, DateTimeOffset now) =>
        Publish(new PaymentMessages.ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationValidity, null));

    private TestStep TheTraceparentIsRemovedFromThePaymentAnswersOf(Guid customer) =>
        Action(_ =>
        {
            var fault = new MessageFaults.RemoveTraceContext(
                MessageFaults.MessageMatch.Of(typeof(PaymentMessages.IPaymentExternalEvent), customer.ToString()));
            switchedOn.Add(fault);
            Shop.Faults.SwitchOn(fault);
            return Task.CompletedTask;
        });

    private static OrderMessages.OrderId OrderOf(Guid customer) =>
        OrderMessages.OrderId.DerivedFrom(CartMessages.ShoppingCartId.Of(customer, 1).Value);
}
