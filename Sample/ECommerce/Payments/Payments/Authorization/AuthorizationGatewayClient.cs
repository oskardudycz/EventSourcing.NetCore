using Core.Events;
using Microsoft.Extensions.Logging;
using Payments.Messaging;
using static Payments.Messaging.PaymentEvent;

namespace Payments.Authorization;

public class AuthorizationGatewayClient(IPaymentGateway paymentGateway, ILogger<AuthorizationGatewayClient> logger):
    IEventHandler<PaymentCanceled>,
    IEventHandler<PaymentTimedOut>
{
    public Task Handle(PaymentCanceled @event, CancellationToken ct) =>
        CallGateway("Canceling payment", new PaymentId(@event.PaymentId), paymentGateway.Cancel, ct);

    public Task Handle(PaymentTimedOut @event, CancellationToken ct) =>
        CallGateway("Expiring the checkout session of payment", new PaymentId(@event.PaymentId),
            paymentGateway.ExpireCheckoutSession, ct);

    private async Task CallGateway(
        string attempt,
        PaymentId paymentId,
        Func<PaymentId, CancellationToken, Task> call,
        CancellationToken ct
    )
    {
        try
        {
            await call(paymentId, ct);
        }
        catch (Exception failedCall) when (failedCall is not OperationCanceledException)
        {
            logger.LogError(failedCall, "{Attempt} {PaymentId} failed", attempt, paymentId);
        }
    }
}
