using Core.Events;
using Core.Messaging;
using Payments.Messaging;
using static Payments.Messaging.PaymentEvent;

namespace Payments.External;

public class PaymentExternalEventForwarder(PaymentSummaries summaries, IMessageBus messageBus):
    IEventHandler<PaymentEvent.PaymentAuthorized>,
    IEventHandler<PaymentEvent.PaymentCaptured>,
    IEventHandler<PaymentCaptureFailed>,
    IEventHandler<PaymentTimedOut>,
    IEventHandler<PaymentAuthorizationExpired>
{
    public async Task Handle(PaymentEvent.PaymentAuthorized @event, CancellationToken ct) =>
        await messageBus.Publish(
            [new Messaging.PaymentAuthorized(await ReferenceIdOf(@event.PaymentId, ct), @event.PaymentId, @event.AuthorizedAt)],
            ct);

    public async Task Handle(PaymentEvent.PaymentCaptured @event, CancellationToken ct) =>
        await messageBus.Publish(
            [new Messaging.PaymentCaptured(await ReferenceIdOf(@event.PaymentId, ct), @event.PaymentId, @event.CapturedAt)],
            ct);

    public Task Handle(PaymentTimedOut @event, CancellationToken ct) =>
        PublishFailure(@event.PaymentId, @event.TimedOutAt, ct);

    public Task Handle(PaymentAuthorizationExpired @event, CancellationToken ct) =>
        PublishFailure(@event.PaymentId, @event.ExpiredAt, ct);

    public Task Handle(PaymentCaptureFailed @event, CancellationToken ct) =>
        PublishFailure(@event.PaymentId, @event.FailedAt, ct);

    private async Task PublishFailure(string paymentId, DateTimeOffset failedAt, CancellationToken ct) =>
        await messageBus.Publish([new PaymentFailed(await ReferenceIdOf(paymentId, ct), paymentId, failedAt)], ct);

    private async Task<string> ReferenceIdOf(string paymentId, CancellationToken ct) =>
        (await summaries.Get(new PaymentId(paymentId), ct))?.ReferenceId
        ?? throw new InvalidOperationException($"Payment '{paymentId}' has no summary yet");
}
