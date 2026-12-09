using Core.Events;
using Core.Messaging;
using Microsoft.Extensions.Logging;
using Payments.Messaging;
using static Payments.Messaging.PaymentEvent;

namespace Payments.Capture;

public class CaptureGatewayClient(
    IPaymentGateway paymentGateway,
    IMessageBus messageBus,
    ILogger<CaptureGatewayClient> logger
): IEventHandler<PaymentCaptureRequested>
{
    public async Task Handle(PaymentCaptureRequested @event, CancellationToken ct)
    {
        try
        {
            await paymentGateway.Capture(new PaymentId(@event.PaymentId), @event.Amount, ct);
        }
        catch (Exception failedCapture) when (failedCapture is not OperationCanceledException)
        {
            logger.LogError(failedCapture, "Capturing payment {PaymentId} failed", @event.PaymentId);

            await messageBus.Publish(
                [new FailPaymentCapture(@event.PaymentId, CaptureFailureReason.UnexpectedError, null)], ct);
        }
    }
}
