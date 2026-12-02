using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Orders.Api.Tests.CustomerOrders;

public static class PaymentRequests
{
    public const string SandboxPayments = "/sandbox/payments";

    public static string CheckoutPageOf(PaymentId paymentId) =>
        $"/sandbox/checkout/{paymentId.Tail}";

    public static TestStep ProviderIsUnreachableFor(PaymentId paymentId) =>
        SwitchPaymentFault(paymentId, SandboxPaymentGateway.Fault.Unreachable, true);

    public static TestStep SwitchPaymentFault(PaymentId paymentId, SandboxPaymentGateway.Fault fault, bool on) =>
        Post($"{SandboxPayments}/{paymentId.Tail}/faults/{fault}", Form("on", on));

    private static RequestOptions Form(string name, bool value) =>
        new()
        {
            Configure = (request, _) =>
                request.Content = new FormUrlEncodedContent([new(name, value ? "true" : "false")])
        };
}
