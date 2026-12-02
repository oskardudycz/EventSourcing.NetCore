using Ogooreck.API;
using Payments.Messaging;
using static Ogooreck.API.ApiSpecification;

namespace Payments.Api.Tests.Messaging;

public static class PaymentRequests
{
    public const string SandboxPayments = "/sandbox/payments";

    public static TestStep SandboxCheckoutPage(string sessionId) =>
        Get($"/sandbox/checkout/{sessionId}");

    public static TestStep ProviderIsUnreachableFor(PaymentId paymentId) =>
        SwitchPaymentFault(paymentId, SandboxPaymentGateway.Fault.Unreachable, true);

    public static TestStep ProviderRefusesEverythingAfterAuthorizing(PaymentId paymentId) =>
        SwitchPaymentFault(paymentId, SandboxPaymentGateway.Fault.RefuseEverythingAfterAuthorizing, true);

    public static TestStep ProviderRefusesTheFirstCaptureOf(PaymentId paymentId) =>
        SwitchPaymentFault(paymentId, SandboxPaymentGateway.Fault.RefuseTheFirstCapture, true);

    public static TestStep SwitchPaymentFault(PaymentId paymentId, SandboxPaymentGateway.Fault fault, bool on) =>
        Post($"{SandboxPayments}/{paymentId.Tail}/faults/{fault}", Form("on", on));

    private static RequestOptions Form(string name, bool value) =>
        new()
        {
            Configure = (request, _) =>
                request.Content = new FormUrlEncodedContent([new(name, value ? "true" : "false")])
        };
}
