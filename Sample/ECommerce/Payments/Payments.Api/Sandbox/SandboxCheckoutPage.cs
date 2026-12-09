using Microsoft.AspNetCore.Mvc;
using Payments.Sandbox;

namespace Payments.Api.Sandbox;

[ApiExplorerSettings(IgnoreApi = true)]
[Route("sandbox/checkout/{sessionId}")]
public class SandboxCheckoutPage(SandboxPaymentGateway gateway): Controller
{
    private const string CheckoutView = "~/Views/Sandbox/Checkout.cshtml";

    public record CheckoutPage(SandboxPaymentGateway.Session Checkout, bool Expired, string? Error);

    [HttpGet]
    public IActionResult Show(string sessionId)
    {
        var session = gateway.SessionOf(sessionId);
        if (session == null)
            return NotFound("Checkout session not found");

        return View(CheckoutView, new CheckoutPage(session, session.Expired, null));
    }

    [HttpPost]
    public async Task<IActionResult> Pay(string sessionId, [FromForm] string cardNumber, CancellationToken ct)
    {
        var session = gateway.SessionOf(sessionId);
        if (session == null)
            return NotFound("Checkout session not found");

        switch (await gateway.Pay(session, cardNumber, ct))
        {
            case SandboxPaymentGateway.Outcome.Paid:
                Response.Headers.Location = session.SuccessUrl.ToString();
                return StatusCode(StatusCodes.Status303SeeOther);
            case SandboxPaymentGateway.Outcome.Declined:
                return View(CheckoutView, new CheckoutPage(session, false, "Your card was declined."));
            case SandboxPaymentGateway.Outcome.UnknownCard:
                return View(CheckoutView, new CheckoutPage(session, false,
                    "Use a test card: 4242 4242 4242 4242 pays, 4000 0000 0000 0002 is declined."));
            default:
                return View(CheckoutView, new CheckoutPage(session, true, null));
        }
    }
}
