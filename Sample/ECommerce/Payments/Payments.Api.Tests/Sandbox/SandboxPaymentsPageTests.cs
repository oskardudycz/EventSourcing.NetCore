using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Payments.Messaging;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Payments.Api.Tests.Messaging.PaymentRequests;
using SandboxPaymentGateway = Payments.Sandbox.SandboxPaymentGateway;

namespace Payments.Api.Tests.Sandbox;

public abstract class SandboxPaymentsPageTests
{
    private const double Amount = 200;

    private readonly PaymentsApi api;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private readonly PaymentId paymentId;
    private readonly TestStep[] paidOrder;

    private SandboxPaymentsPageTests(PaymentsApi api)
    {
        this.api = api;
        paymentId = PaymentId.DerivedFrom(referenceId);
        paidOrder =
        [
            Publish(new AuthorizePayment(paymentId.Value, referenceId, Amount, null, null)),
            CreateCheckoutSession(paymentId, referenceId, new Uri("http://localhost/shop/orders/paid"),
                new Uri("http://localhost/shop/orders/canceled")),
            Publish(new ConfirmPaymentAuthorization(paymentId.Value, new Time(api).Now.AddDays(7), null))
        ];
    }

    private SandboxPaymentGateway PaymentGateway => api.Services.GetRequiredService<SandboxPaymentGateway>();

    public class PaymentsPage(PaymentsApi api): SandboxPaymentsPageTests(api)
    {
        [Fact]
        public Task ThePageListsTheCallsOfEachPayment() =>
            api.Given(Scenario(paidOrder, Publish(new CapturePayment(paymentId.Value, null))))
                .When(SandboxPaymentsPage())
                .Then([
                    ExpectResponse(OK, HtmlContaining(paymentId.Tail, "checkout-session:", $"capture:{Amount}"))
                ], ct);

        [Fact]
        public Task APaymentWithAFaultSwitchedOnOffersToSwitchItOff() =>
            api.Given(Scenario(paidOrder, ProviderRefusesTheFirstCaptureOf(paymentId)))
                .When(SandboxPaymentsPage())
                .Then([
                    ExpectResponse(OK, HtmlContaining(
                        $"/sandbox/payments/{paymentId.Tail}/faults/RefuseTheFirstCapture",
                        "Switch off: RefuseTheFirstCapture"))
                ], ct);
    }

    public class SwitchingAFault(PaymentsApi api): SandboxPaymentsPageTests(api)
    {
        [Fact]
        public async Task SwitchingAFaultOnReturnsToThePaymentsPage()
        {
            await api.Given(paidOrder)
                .When(ProviderRefusesTheFirstCaptureOf(paymentId))
                .Then([ExpectResponse(SeeOther, RedirectsTo(SandboxPayments))], ct);

            PaymentGateway.FaultsOf(paymentId).ShouldBe([SandboxPaymentGateway.Fault.RefuseTheFirstCapture]);
        }

        [Fact]
        public async Task SwitchingAFaultOffClearsItForThePayment()
        {
            await api.Given(Scenario(paidOrder, ProviderIsUnreachableFor(paymentId)))
                .When(SwitchPaymentFault(paymentId, SandboxPaymentGateway.Fault.Unreachable, false))
                .Then([ExpectResponse(SeeOther)], ct);

            PaymentGateway.FaultsOf(paymentId).ShouldBeEmpty();
        }
    }
}
