using Microsoft.AspNetCore.Mvc;
using Payments.Messaging;
using SandboxPaymentGateway = Payments.Sandbox.SandboxPaymentGateway;

namespace Payments.Api.Sandbox;

[ApiExplorerSettings(IgnoreApi = true)]
[Route("sandbox/payments")]
public class SandboxPaymentsPage(SandboxPaymentGateway gateway): Controller
{
    public record FaultSwitch(SandboxPaymentGateway.Fault Fault, bool On);

    public record PaymentRow(string PaymentTail, IReadOnlyList<string> Calls, IReadOnlyList<FaultSwitch> Faults);

    [HttpGet]
    public IActionResult Show() =>
        View("~/Views/Sandbox/Payments.cshtml", gateway.Payments().Select(RowOf).ToList());

    [HttpPost("{paymentTail}/faults/{fault}")]
    public IActionResult SwitchFault(string paymentTail, SandboxPaymentGateway.Fault fault, [FromForm] bool on)
    {
        var paymentId = new PaymentId($"urn:ecommerce:payment:{paymentTail}");

        if (on)
            gateway.SwitchOn(paymentId, fault);
        else
            gateway.SwitchOff(paymentId, fault);

        Response.Headers.Location = "/sandbox/payments";
        return StatusCode(StatusCodes.Status303SeeOther);
    }

    private static PaymentRow RowOf(SandboxPaymentGateway.PaymentCalls payment) =>
        new(
            payment.PaymentId.Tail,
            payment.Calls,
            Enum.GetValues<SandboxPaymentGateway.Fault>()
                .Select(fault => new FaultSwitch(fault, payment.Faults.Contains(fault)))
                .ToList());
}
