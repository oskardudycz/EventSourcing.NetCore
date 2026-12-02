namespace Orders.Api.Tests.CustomerOrders;

public class SandboxPaymentGateway
{
    public enum Fault
    {
        RefuseTheFirstCapture,
        Unreachable,
        RefuseEverythingAfterAuthorizing
    }

    public IReadOnlyList<string> CallsFor(PaymentId paymentId) => throw new NotImplementedException();
}
