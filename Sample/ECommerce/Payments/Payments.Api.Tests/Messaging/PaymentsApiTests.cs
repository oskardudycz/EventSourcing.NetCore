using System.Globalization;
using Ogooreck.API;
using Payments.Messaging;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Payments.Api.Tests.Messaging.PaymentRequests;

namespace Payments.Api.Tests.Messaging;

public abstract class PaymentsApiTests
{
    private const string NotImplemented = "Not implemented: payments module";
    private static readonly TimeSpan PaymentValidity = TimeSpan.FromHours(24);
    private static readonly TimeSpan AuthorizationValidity = TimeSpan.FromDays(7);
    private const double Amount = 62.5;

    private readonly PaymentsApi api;
    private readonly Time time = new();
    private readonly SandboxPaymentGateway paymentGateway = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private readonly PaymentId paymentId;

    private readonly DateTimeOffset requestedAt;
    private readonly DateTimeOffset captureBefore;
    private readonly TestStep[] requestedPayment;
    private readonly TestStep[] authorizedPayment;
    private readonly TestStep[] capturedPayment;

    private PaymentsApiTests(PaymentsApi api)
    {
        this.api = api;
        paymentId = PaymentId.DerivedFrom(referenceId);
        requestedAt = time.Now;
        captureBefore = requestedAt + AuthorizationValidity;
        requestedPayment = [Publish(new AuthorizePayment(paymentId.Value, referenceId, Amount, null, null))];
        authorizedPayment = Scenario(requestedPayment,
            Publish(new ConfirmPaymentAuthorization(paymentId.Value, captureBefore, null)));
        capturedPayment = Scenario(authorizedPayment, Publish(new CapturePayment(paymentId.Value, null)));
    }

    public class AuthorizingPayment(PaymentsApi api): PaymentsApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public async Task AuthorizePayment_RecordsTheRequestAndAsksTheProviderForNothing_UntilTheCustomerPays()
        {
            await api.Given()
                .When(Publish(new AuthorizePayment(paymentId.Value, referenceId, Amount, null, null)))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentAuthorizationRequested(
                        paymentId.Value, referenceId, Amount, requestedAt, requestedAt + PaymentValidity)),
                    ExpectNothingPublished()
                ], ct);

            paymentGateway.CallsFor(paymentId).ShouldBeEmpty();
        }

        [Fact(Skip = NotImplemented)]
        public Task AuthorizePayment_ChangesNothing_ForTheSameReferenceAgain() =>
            api.Given(requestedPayment)
                .When(Publish(new AuthorizePayment(paymentId.Value, referenceId, Amount, null, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task ConfirmPaymentAuthorization_TellsTheRequesterThePaymentIsAuthorized() =>
            api.Given(requestedPayment)
                .When(Publish(new ConfirmPaymentAuthorization(paymentId.Value, captureBefore, null)))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentAuthorized(paymentId.Value, requestedAt, captureBefore)),
                    ExpectPublished(new PaymentAuthorized(referenceId, paymentId.Value, requestedAt))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task ConfirmPaymentAuthorization_ChangesNothing_ForAnAuthorizedPayment() =>
            api.Given(authorizedPayment)
                .When(Publish(new ConfirmPaymentAuthorization(paymentId.Value, captureBefore, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class CapturingPayment(PaymentsApi api): PaymentsApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public async Task CapturePayment_AsksTheProviderAndTellsTheRequesterOnlyOnceTheProviderConfirmed()
        {
            await api.Given(authorizedPayment)
                .When(Publish(new CapturePayment(paymentId.Value, null)))
                .Then([
                    ExpectAppended(
                        new PaymentEvent.PaymentCaptureRequested(paymentId.Value, Amount, requestedAt),
                        new PaymentEvent.PaymentCaptured(paymentId.Value, Amount, requestedAt)),
                    ExpectPublished(new PaymentCaptured(referenceId, paymentId.Value, requestedAt))
                ], ct);

            paymentGateway.CallsFor(paymentId).ShouldContain(string.Create(CultureInfo.InvariantCulture, $"capture:{Amount}"));
        }

        [Fact(Skip = NotImplemented)]
        public Task CapturePayment_FailsThePayment_WhenTheProviderRefusesTheCapture() =>
            api.Given(Scenario(authorizedPayment, ProviderRefusesTheFirstCaptureOf(paymentId)))
                .When(Publish(new CapturePayment(paymentId.Value, null)))
                .Then([
                    ExpectAppended(
                        new PaymentEvent.PaymentCaptureRequested(paymentId.Value, Amount, requestedAt),
                        new PaymentEvent.PaymentCaptureFailed(
                            paymentId.Value, CaptureFailureReason.UnexpectedError, requestedAt)),
                    ExpectPublished(new PaymentFailed(referenceId, paymentId.Value, requestedAt))
                ], ct);
    }

    public class CancelingPayment(PaymentsApi api): PaymentsApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public async Task CancelPayment_ReleasesTheHoldAtTheProviderWithoutTellingAnyone_ForAnAuthorizedPayment()
        {
            await api.Given(authorizedPayment)
                .When(Publish(new CancelPayment(paymentId.Value, null)))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentCanceled(paymentId.Value, requestedAt)),
                    ExpectNothingPublished()
                ], ct);

            paymentGateway.CallsFor(paymentId).ShouldContain("cancel");
        }

        [Fact(Skip = NotImplemented)]
        public Task CancelPayment_KeepsTheCancellation_WhenTheProviderRefusesToCancel() =>
            api.Given(Scenario(authorizedPayment, ProviderRefusesEverythingAfterAuthorizing(paymentId)))
                .When(Publish(new CancelPayment(paymentId.Value, null)))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentCanceled(paymentId.Value, requestedAt)),
                    ExpectNothingPublished()
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task CancelPayment_ChangesNothing_ForACapturedPayment() =>
            api.Given(capturedPayment)
                .When(Publish(new CancelPayment(paymentId.Value, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class TimingOut(PaymentsApi api): PaymentsApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public async Task APaymentTheCustomerNeverPaysTimesOutAndFails_OnceItsValidityPasses()
        {
            var timedOutAt = requestedAt + PaymentValidity;

            await api.Given(requestedPayment)
                .When(time.Passes(PaymentValidity))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentTimedOut(paymentId.Value, timedOutAt)),
                    ExpectPublished(new PaymentFailed(referenceId, paymentId.Value, timedOutAt))
                ], ct);

            paymentGateway.CallsFor(paymentId).ShouldContain("expire-checkout-session");
        }

        [Fact(Skip = NotImplemented)]
        public Task APaymentTimesOut_EvenWhenTheProviderRefusesToExpireTheCheckoutSession()
        {
            var timedOutAt = requestedAt + PaymentValidity;

            return api.Given(Scenario(requestedPayment, ProviderIsUnreachableFor(paymentId)))
                .When(time.Passes(PaymentValidity))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentTimedOut(paymentId.Value, timedOutAt)),
                    ExpectPublished(new PaymentFailed(referenceId, paymentId.Value, timedOutAt))
                ], ct);
        }

        [Fact(Skip = NotImplemented)]
        public Task APaymentDoesNotTimeOut_BeforeItsValidityPasses() =>
            api.Given(requestedPayment)
                .When(time.Passes(PaymentValidity - TimeSpan.FromMinutes(1)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task ATimedOutPaymentTimesOutOnlyOnce_WhenTimePassesAgain() =>
            api.Given(Scenario(requestedPayment, time.Passes(PaymentValidity)))
                .When(time.Passes(TimeSpan.FromMinutes(1)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task AnAuthorizedPaymentNeverTimesOut() =>
            api.Given(authorizedPayment)
                .When(time.Passes(PaymentValidity))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class ExpiringAuthorization(PaymentsApi api): PaymentsApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public Task AHoldThatIsNeverCapturedExpiresAndFailsThePayment_OnceItsDeadlinePasses() =>
            api.Given(authorizedPayment)
                .When(time.Passes(AuthorizationValidity))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentAuthorizationExpired(paymentId.Value, captureBefore)),
                    ExpectPublished(new PaymentFailed(referenceId, paymentId.Value, captureBefore))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task AHoldDoesNotExpire_BeforeItsDeadline() =>
            api.Given(authorizedPayment)
                .When(time.Passes(AuthorizationValidity - TimeSpan.FromMinutes(1)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task AnExpiredHoldExpiresOnlyOnce_WhenTimePassesAgain() =>
            api.Given(Scenario(authorizedPayment, time.Passes(AuthorizationValidity)))
                .When(time.Passes(TimeSpan.FromDays(1)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task ACanceledPaymentNeverExpires() =>
            api.Given(Scenario(authorizedPayment, Publish(new CancelPayment(paymentId.Value, null))))
                .When(time.Passes(AuthorizationValidity))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task ACapturedPaymentNeverExpires() =>
            api.Given(capturedPayment)
                .When(time.Passes(AuthorizationValidity))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact(Skip = NotImplemented)]
        public Task CapturePayment_ChangesNothing_AfterTheHoldExpired() =>
            api.Given(Scenario(authorizedPayment, time.Passes(AuthorizationValidity)))
                .When(Publish(new CapturePayment(paymentId.Value, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class SandboxCheckoutPage(PaymentsApi api): PaymentsApiTests(api)
    {
        [Fact]
        public Task ACheckoutSessionThatDoesNotExistIsNotFound() =>
            api.Given()
                .When(PaymentRequests.SandboxCheckoutPage(Guid.NewGuid().ToString()))
                .Then([ExpectResponse(NotFound)], ct);
    }
}
