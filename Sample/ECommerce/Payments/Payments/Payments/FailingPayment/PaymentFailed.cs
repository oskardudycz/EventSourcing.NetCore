using Core.Events;
using Marten;
using Payments.Payments.DiscardingPayment;
using Payments.Payments.TimingOutPayment;

namespace Payments.Payments.FailingPayment;

public record PaymentFailed(
    Guid OrderId,
    Guid PaymentId,
    decimal Amount,
    DateTime FailedAt,
    PaymentFailReason FailReason
): IExternalEvent
{
    public static PaymentFailed Create(
        Guid paymentId,
        Guid orderId,
        decimal amount,
        DateTime failedAt,
        PaymentFailReason failReason
    ) => new(paymentId, orderId, amount, failedAt, failReason);
}


public class TransformIntoPaymentFailed(
    IEventBus eventBus,
    IQuerySession querySession):
    IEventHandler<MessageEnvelope<PaymentDiscarded>>,
    IEventHandler<MessageEnvelope<PaymentTimedOut>>
{
    public async Task Handle(MessageEnvelope<PaymentDiscarded> @event, CancellationToken cancellationToken)
    {
        var payment = await querySession.LoadAsync<Payment>(@event.Message.PaymentId, cancellationToken);

        // TODO: This should be handled internally by event bus, or this event should be stored in the outbox stream
        var externalEvent = new MessageEnvelope<PaymentFailed>(
            PaymentFailed.Create(
                @event.Message.PaymentId,
                payment!.OrderId,
                payment.Amount,
                @event.Message.DiscardedAt,
                PaymentFailReason.Discarded
            ),
            @event.Metadata
        );

        await eventBus.Publish(externalEvent, cancellationToken);
    }

    public async Task Handle(MessageEnvelope<PaymentTimedOut> @event, CancellationToken cancellationToken)
    {
        var payment = await querySession.LoadAsync<Payment>(@event.Message.PaymentId, cancellationToken);

        // TODO: This should be handled internally by event bus, or this event should be stored in the outbox stream
        var externalEvent = new MessageEnvelope<PaymentFailed>(
            PaymentFailed.Create(
                @event.Message.PaymentId,
                payment!.OrderId,
                payment.Amount,
                @event.Message.TimedOutAt,
                PaymentFailReason.Discarded
            ),
            @event.Metadata
        );

        await eventBus.Publish(externalEvent, cancellationToken);
    }
}
