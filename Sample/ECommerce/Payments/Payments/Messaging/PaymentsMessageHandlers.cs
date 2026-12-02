using Bielu.AspNetCore.AsyncApi.Attributes;

namespace Payments.Messaging;

[AsyncApi("payments")]
public class PaymentsMessageHandlers
{
    [Channel("payments-requests")]
    [ReceiveOperation(typeof(AuthorizePayment), OperationId = "payments-requests_receive_authorizePayment",
        Description = "Records a payment that waits for the customer to authorize it on the payment provider's page.")]
    [Message(typeof(AuthorizePayment), Title = nameof(AuthorizePayment),
        Description =
            "Asks for a payment of the amount. The payment waits until the customer authorizes it on the payment provider's page.")]
    public void AuthorizePayment(AuthorizePayment command) => throw new NotImplementedException();

    [Channel("payments-requests")]
    [ReceiveOperation(typeof(CapturePayment), OperationId = "payments-requests_receive_capturePayment",
        Description = "Asks the payment provider to charge the customer.")]
    [Message(typeof(CapturePayment), Title = nameof(CapturePayment),
        Description = "Asks to charge the customer the authorized amount.")]
    public void CapturePayment(CapturePayment command) => throw new NotImplementedException();

    [Channel("payments-requests")]
    [ReceiveOperation(typeof(CancelPayment), OperationId = "payments-requests_receive_cancelPayment",
        Description = "Cancels the authorized payment, so the customer is never charged.")]
    [Message(typeof(CancelPayment), Title = nameof(CancelPayment),
        Description = "Cancels an authorized payment before the customer is charged.")]
    public void CancelPayment(CancelPayment command) => throw new NotImplementedException();

    [Channel("payments-internal")]
    [ReceiveOperation(typeof(ConfirmPaymentAuthorization),
        OperationId = "payments-internal_receive_confirmPaymentAuthorization",
        Description =
            "Records that the payment is authorized, and the date by which the shop must charge the customer.")]
    [Message(typeof(ConfirmPaymentAuthorization), Title = nameof(ConfirmPaymentAuthorization),
        Description =
            "The payment provider's answer: the payment is authorized. The provider keeps the amount for the shop until the date by which the shop must charge the customer.")]
    public void ConfirmPaymentAuthorization(ConfirmPaymentAuthorization command) =>
        throw new NotImplementedException();

    [Channel("payments-internal")]
    [ReceiveOperation(typeof(ConfirmPaymentCapture), OperationId = "payments-internal_receive_confirmPaymentCapture",
        Description = "Records that the customer was charged.")]
    [Message(typeof(ConfirmPaymentCapture), Title = nameof(ConfirmPaymentCapture),
        Description = "The payment provider's answer: the customer was charged.")]
    public void ConfirmPaymentCapture(ConfirmPaymentCapture command) => throw new NotImplementedException();

    [Channel("payments-internal")]
    [ReceiveOperation(typeof(FailPaymentCapture), OperationId = "payments-internal_receive_failPaymentCapture",
        Description = "Records that charging the customer failed.")]
    [Message(typeof(FailPaymentCapture), Title = nameof(FailPaymentCapture),
        Description = "Records that charging the customer failed, and why.")]
    public void FailPaymentCapture(FailPaymentCapture command) => throw new NotImplementedException();

    [Channel("payments-internal")]
    [ReceiveOperation(typeof(TimeOutPayment), OperationId = "payments-internal_receive_timeOutPayment",
        Description = "Fails the payment, because the customer did not pay in time.")]
    [Message(typeof(TimeOutPayment), Title = nameof(TimeOutPayment),
        Description = "Fails a payment that the customer did not pay in time.")]
    public void TimeOutPayment(TimeOutPayment command) => throw new NotImplementedException();

    [Channel("payments-internal")]
    [ReceiveOperation(typeof(ExpirePaymentAuthorization),
        OperationId = "payments-internal_receive_expirePaymentAuthorization",
        Description = "Fails the payment, because its authorization ran out before the shop charged the customer.")]
    [Message(typeof(ExpirePaymentAuthorization), Title = nameof(ExpirePaymentAuthorization),
        Description = "Fails a payment whose authorization ran out before the shop charged the customer.")]
    public void ExpirePaymentAuthorization(ExpirePaymentAuthorization command) =>
        throw new NotImplementedException();

    [Channel("payments-responses")]
    [SendOperation(typeof(PaymentAuthorized), OperationId = "payments-responses_send_onAuthorized",
        Description = "Tells the requester that the payment is authorized.")]
    [Message(typeof(PaymentAuthorized), Title = nameof(PaymentAuthorized),
        Description =
            "The payment is authorized: the payment provider keeps the amount for the requester. The customer is not charged yet.")]
    public void OnAuthorized(PaymentAuthorized @event) => throw new NotImplementedException();

    [Channel("payments-responses")]
    [SendOperation(typeof(PaymentCaptured), OperationId = "payments-responses_send_onCaptured",
        Description = "Tells the requester that the customer was charged.")]
    [Message(typeof(PaymentCaptured), Title = nameof(PaymentCaptured), Description = "The customer was charged.")]
    public void OnCaptured(PaymentCaptured @event) => throw new NotImplementedException();

    [Channel("payments-responses")]
    [SendOperation(typeof(PaymentFailed), OperationId = "payments-responses_send_onCaptureFailed",
        Description = "Tells the requester that the payment failed.")]
    [Message(typeof(PaymentFailed), Title = nameof(PaymentFailed), Description = PaymentFailedDescription)]
    public void OnCaptureFailed(PaymentFailed @event) => throw new NotImplementedException();

    [Channel("payments-responses")]
    [SendOperation(typeof(PaymentFailed), OperationId = "payments-responses_send_onTimedOut",
        Description = "Tells the requester that the payment failed.")]
    [Message(typeof(PaymentFailed), Title = nameof(PaymentFailed), Description = PaymentFailedDescription)]
    public void OnTimedOut(PaymentFailed @event) => throw new NotImplementedException();

    [Channel("payments-responses")]
    [SendOperation(typeof(PaymentFailed), OperationId = "payments-responses_send_onAuthorizationExpired",
        Description = "Tells the requester that the payment failed.")]
    [Message(typeof(PaymentFailed), Title = nameof(PaymentFailed), Description = PaymentFailedDescription)]
    public void OnAuthorizationExpired(PaymentFailed @event) => throw new NotImplementedException();

    private const string PaymentFailedDescription =
        "The payment failed: the customer did not authorize it in time, the authorization ran out, or charging the customer failed.";
}
