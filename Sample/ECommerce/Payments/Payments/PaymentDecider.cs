using Payments.Messaging;
using static Payments.Messaging.PaymentEvent;

namespace Payments;

public static class PaymentDecider
{
    private static readonly PaymentEvent[] NoEvents = [];

    public static PaymentEvent[] Decide(object command, Payment state) =>
        command switch
        {
            AuthorizePayment authorize => RequestAuthorization(authorize, state),
            RecordCheckoutSession record => RecordCheckoutSession(record, state),
            ConfirmPaymentAuthorization confirm => ConfirmAuthorization(confirm, state),
            CapturePayment capture => RequestCapture(capture, state),
            ConfirmPaymentCapture confirm => ConfirmCapture(confirm, state),
            FailPaymentCapture fail => FailCapture(fail, state),
            CancelPayment cancel => Cancel(cancel, state),
            TimeOutPayment timeOut => TimeOut(timeOut, state),
            ExpirePaymentAuthorization expire => ExpireAuthorization(expire, state),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, null)
        };

    public static PaymentEvent[] RequestAuthorization(AuthorizePayment command, Payment state)
    {
        if (state.Exists)
            return NoEvents;

        return
        [
            new PaymentAuthorizationRequested(
                command.PaymentId,
                command.ReferenceId,
                command.Amount,
                command.Now.GetValueOrDefault(),
                command.TimesOutAt.GetValueOrDefault())
        ];
    }

    public static PaymentEvent[] RecordCheckoutSession(RecordCheckoutSession command, Payment state)
    {
        var recordedAt = command.Now.GetValueOrDefault();

        if (state.Status != PaymentStatus.Pending || state.OpenCheckoutSession(recordedAt) != null)
            return NoEvents;

        return [new CheckoutSessionCreated(state.PaymentId!, command.Session.Url, command.Session.ExpiresAt)];
    }

    public static PaymentEvent[] ConfirmAuthorization(ConfirmPaymentAuthorization command, Payment state)
    {
        if (state.Status != PaymentStatus.Pending)
            return NoEvents;

        return [new PaymentEvent.PaymentAuthorized(state.PaymentId!, command.Now.GetValueOrDefault(), command.CaptureBefore)];
    }

    public static PaymentEvent[] RequestCapture(CapturePayment command, Payment state)
    {
        if (state.Status != PaymentStatus.Authorized)
            return NoEvents;

        return [new PaymentCaptureRequested(state.PaymentId!, state.Amount, command.Now.GetValueOrDefault())];
    }

    public static PaymentEvent[] ConfirmCapture(ConfirmPaymentCapture command, Payment state)
    {
        if (state.Status != PaymentStatus.CaptureRequested)
            return NoEvents;

        return [new PaymentEvent.PaymentCaptured(state.PaymentId!, state.Amount, command.Now.GetValueOrDefault())];
    }

    public static PaymentEvent[] FailCapture(FailPaymentCapture command, Payment state)
    {
        if (state.Status != PaymentStatus.CaptureRequested)
            return NoEvents;

        return [new PaymentCaptureFailed(state.PaymentId!, command.Reason, command.Now.GetValueOrDefault())];
    }

    public static PaymentEvent[] Cancel(CancelPayment command, Payment state)
    {
        if (state.Status != PaymentStatus.Authorized)
            return NoEvents;

        return [new PaymentCanceled(state.PaymentId!, command.Now.GetValueOrDefault())];
    }

    public static PaymentEvent[] TimeOut(TimeOutPayment command, Payment state)
    {
        if (state.Status != PaymentStatus.Pending || command.TimedOutAt < state.TimesOutAt)
            return NoEvents;

        return [new PaymentTimedOut(state.PaymentId!, command.TimedOutAt)];
    }

    public static PaymentEvent[] ExpireAuthorization(ExpirePaymentAuthorization command, Payment state)
    {
        if (state.Status != PaymentStatus.Authorized || command.ExpiredAt < state.CaptureBefore)
            return NoEvents;

        return [new PaymentAuthorizationExpired(state.PaymentId!, command.ExpiredAt)];
    }
}
