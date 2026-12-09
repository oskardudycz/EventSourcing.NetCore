using Ogooreck.BusinessLogic;
using Payments.Messaging;
using Shouldly;
using static Payments.Messaging.PaymentEvent;

namespace Payments.Tests;

public class PaymentTests
{
    private readonly DeciderSpecification<object, PaymentEvent, Payment> spec =
        Specification.For<object, PaymentEvent, Payment>(PaymentDecider.Decide, Payment.Evolve, Payment.Initial);

    private static readonly Action<PaymentEvent[]> Nothing = events => events.ShouldBeEmpty();

    private readonly string paymentId = $"urn:ecommerce:payment:{Guid.NewGuid()}";
    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private const double Amount = 62.5;
    private readonly DateTimeOffset now;
    private readonly DateTimeOffset timesOutAt;
    private readonly DateTimeOffset captureBefore;
    private readonly CheckoutSession checkoutSession;
    private readonly CheckoutSession nextCheckoutSession;

    private readonly PaymentAuthorizationRequested authorizationRequested;
    private readonly PaymentEvent.PaymentAuthorized authorized;
    private readonly PaymentCaptureRequested captureRequested;
    private readonly PaymentEvent.PaymentCaptured captured;
    private readonly PaymentCaptureFailed captureFailed;
    private readonly PaymentCanceled canceled;
    private readonly CheckoutSessionCreated checkoutSessionCreated;
    private readonly PaymentTimedOut timedOut;
    private readonly PaymentAuthorizationExpired authorizationExpired;

    public PaymentTests()
    {
        now = DateTimeOffset.Now;
        timesOutAt = now.AddMinutes(15);
        captureBefore = now.AddDays(7);
        checkoutSession = new CheckoutSession(new Uri("https://checkout.example/c/pay/1"), now.AddMinutes(30));
        nextCheckoutSession = new CheckoutSession(new Uri("https://checkout.example/c/pay/2"), now.AddMinutes(70));

        authorizationRequested = new PaymentAuthorizationRequested(paymentId, referenceId, Amount, now, timesOutAt);
        authorized = new PaymentEvent.PaymentAuthorized(paymentId, now, captureBefore);
        captureRequested = new PaymentCaptureRequested(paymentId, Amount, now);
        captured = new PaymentEvent.PaymentCaptured(paymentId, Amount, now);
        captureFailed = new PaymentCaptureFailed(paymentId, CaptureFailureReason.UnexpectedError, now);
        canceled = new PaymentCanceled(paymentId, now);
        checkoutSessionCreated = new CheckoutSessionCreated(paymentId, checkoutSession.Url, checkoutSession.ExpiresAt);
        timedOut = new PaymentTimedOut(paymentId, timesOutAt);
        authorizationExpired = new PaymentAuthorizationExpired(paymentId, captureBefore);
    }

    private ConfirmPaymentAuthorization ConfirmAuthorization => new(paymentId, captureBefore, now);
    private CapturePayment RequestCapture => new(paymentId, now);
    private ConfirmPaymentCapture ConfirmCapture => new(paymentId, now);
    private FailPaymentCapture FailCapture => new(paymentId, CaptureFailureReason.UnexpectedError, now);
    private CancelPayment Cancel => new(paymentId, now);
    private TimeOutPayment TimeOut => new(paymentId, timesOutAt);
    private ExpirePaymentAuthorization ExpireAuthorization => new(paymentId, captureBefore);

    [Fact]
    public void RequestingAuthorization_EmitsPaymentAuthorizationRequested() =>
        spec.Given()
            .When(new AuthorizePayment(paymentId, referenceId, Amount, now, timesOutAt))
            .Then(authorizationRequested);

    [Fact]
    public void RequestingAuthorizationTwice_EmitsNothing() =>
        spec.Given(authorizationRequested)
            .When(new AuthorizePayment(paymentId, referenceId, Amount, now, timesOutAt))
            .Then(Nothing);

    [Fact]
    public void ConfirmingAPendingAuthorization_EmitsPaymentAuthorizedWithItsDeadline() =>
        spec.Given(authorizationRequested)
            .When(ConfirmAuthorization)
            .Then(authorized);

    [Fact]
    public void RequestingCaptureOfAnAuthorizedPayment_EmitsPaymentCaptureRequestedForTheAuthorizedAmount() =>
        spec.Given(authorizationRequested, authorized)
            .When(RequestCapture)
            .Then(captureRequested);

    [Fact]
    public void RequestingCaptureOfAPaymentThatWasNeverAuthorized_EmitsNothing() =>
        spec.Given(authorizationRequested)
            .When(RequestCapture)
            .Then(Nothing);

    [Fact]
    public void RequestingCaptureTwice_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized, captureRequested)
            .When(RequestCapture)
            .Then(Nothing);

    [Fact]
    public void ConfirmingARequestedCapture_EmitsPaymentCapturedForTheAuthorizedAmount() =>
        spec.Given(authorizationRequested, authorized, captureRequested)
            .When(ConfirmCapture)
            .Then(captured);

    [Fact]
    public void ConfirmingACaptureThatWasNeverRequested_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized)
            .When(ConfirmCapture)
            .Then(Nothing);

    [Fact]
    public void ConfirmingACapturedPayment_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized, captureRequested, captured)
            .When(ConfirmCapture)
            .Then(Nothing);

    [Fact]
    public void ConfirmingAFailedCapture_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized, captureRequested, captureFailed)
            .When(ConfirmCapture)
            .Then(Nothing);

    [Fact]
    public void FailingARequestedCapture_EmitsPaymentCaptureFailedWithTheReason() =>
        spec.Given(authorizationRequested, authorized, captureRequested)
            .When(FailCapture)
            .Then(captureFailed);

    [Fact]
    public void FailingACaptureThatWasNeverRequested_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized)
            .When(FailCapture)
            .Then(Nothing);

    [Fact]
    public void FailingACapturedPayment_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized, captureRequested, captured)
            .When(FailCapture)
            .Then(Nothing);

    [Fact]
    public void CancelingAnAuthorizedPayment_EmitsPaymentCanceled() =>
        spec.Given(authorizationRequested, authorized)
            .When(Cancel)
            .Then(canceled);

    [Fact]
    public void VoidingAPaymentWithARequestedCapture_EmitsNothingBecauseTheMoneyIsAlreadyMoving() =>
        spec.Given(authorizationRequested, authorized, captureRequested)
            .When(Cancel)
            .Then(Nothing);

    [Fact]
    public void VoidingACapturedPayment_EmitsNothingBecauseTheMoneyAlreadyMoved() =>
        spec.Given(authorizationRequested, authorized, captureRequested, captured)
            .When(Cancel)
            .Then(Nothing);

    [Fact]
    public void RecordingACheckoutSessionForAPendingPayment_EmitsCheckoutSessionCreated() =>
        spec.Given(authorizationRequested)
            .When(new RecordCheckoutSession(paymentId, checkoutSession, now))
            .Then(checkoutSessionCreated);

    [Fact]
    public void RecordingAnotherSessionWhileOneIsOpen_EmitsNothing() =>
        spec.Given(authorizationRequested, checkoutSessionCreated)
            .When(new RecordCheckoutSession(paymentId, nextCheckoutSession, now.AddMinutes(29)))
            .Then(Nothing);

    [Fact]
    public void RecordingASessionAfterTheOpenOneExpired_EmitsCheckoutSessionCreatedForTheSamePayment() =>
        spec.Given(authorizationRequested, checkoutSessionCreated)
            .When(new RecordCheckoutSession(paymentId, nextCheckoutSession, checkoutSession.ExpiresAt))
            .Then(new CheckoutSessionCreated(paymentId, nextCheckoutSession.Url, nextCheckoutSession.ExpiresAt));

    [Fact]
    public void RecordingASessionForAnAuthorizedPayment_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized)
            .When(new RecordCheckoutSession(paymentId, checkoutSession, now))
            .Then(Nothing);

    [Fact]
    public void RecordingASessionForATimedOutPayment_EmitsNothing() =>
        spec.Given(authorizationRequested, timedOut)
            .When(new RecordCheckoutSession(paymentId, checkoutSession, now))
            .Then(Nothing);

    [Fact]
    public void TimingOutAPendingAuthorization_EmitsPaymentTimedOut() =>
        spec.Given(authorizationRequested)
            .When(TimeOut)
            .Then(timedOut);

    [Fact]
    public void TimingOutBeforeItsDeadline_EmitsNothing() =>
        spec.Given(authorizationRequested)
            .When(new TimeOutPayment(paymentId, timesOutAt.AddMinutes(-1)))
            .Then(Nothing);

    [Fact]
    public void ExpiringAnAuthorizedPayment_EmitsPaymentAuthorizationExpired() =>
        spec.Given(authorizationRequested, authorized)
            .When(ExpireAuthorization)
            .Then(authorizationExpired);

    [Fact]
    public void ExpiringBeforeItsDeadline_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized)
            .When(new ExpirePaymentAuthorization(paymentId, captureBefore.AddMinutes(-1)))
            .Then(Nothing);

    [Fact]
    public void ExpiringAnAuthorizationThatWasNeverGranted_EmitsNothing() =>
        spec.Given(authorizationRequested)
            .When(ExpireAuthorization)
            .Then(Nothing);

    [Fact]
    public void ExpiringAPaymentWithARequestedCapture_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized, captureRequested)
            .When(ExpireAuthorization)
            .Then(Nothing);

    [Fact]
    public void ConfirmingAnAuthorizedPayment_EmitsNothing() =>
        SettlingAgainEmitsNothing(authorized, ConfirmAuthorization);

    [Fact]
    public void ConfirmingATimedOutPayment_EmitsNothing() =>
        SettlingAgainEmitsNothing(timedOut, ConfirmAuthorization);

    [Fact]
    public void TimingOutAnAuthorizedPayment_EmitsNothing() =>
        SettlingAgainEmitsNothing(authorized, TimeOut);

    [Fact]
    public void TimingOutATimedOutPayment_EmitsNothing() =>
        SettlingAgainEmitsNothing(timedOut, TimeOut);

    [Fact]
    public void RequestingCaptureOfACanceledPayment_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized, canceled)
            .When(RequestCapture)
            .Then(Nothing);

    [Fact]
    public void RequestingCaptureOfAnExpiredAuthorization_EmitsNothing() =>
        spec.Given(authorizationRequested, authorized, authorizationExpired)
            .When(RequestCapture)
            .Then(Nothing);

    private void SettlingAgainEmitsNothing(PaymentEvent settledEvent, object settleAgain) =>
        spec.Given(authorizationRequested, settledEvent)
            .When(settleAgain)
            .Then(Nothing);
}
