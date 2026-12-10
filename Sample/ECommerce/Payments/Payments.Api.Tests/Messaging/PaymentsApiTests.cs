using System.Globalization;
using System.Net.Http.Json;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Payments.Api.CheckoutSessions;
using Payments.Messaging;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Payments.Api.Tests.Messaging.PaymentRequests;
using SandboxPaymentGateway = Payments.Sandbox.SandboxPaymentGateway;

namespace Payments.Api.Tests.Messaging;

public abstract class PaymentsApiTests
{
    private static readonly TimeSpan PaymentValidity = TimeSpan.FromHours(24);
    private static readonly TimeSpan AuthorizationValidity = TimeSpan.FromDays(7);
    private const double Amount = 62.5;

    private readonly PaymentsApi api;
    private readonly Time time;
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
        time = new Time(api);
        paymentId = PaymentId.DerivedFrom(referenceId);
        requestedAt = time.Now;
        captureBefore = requestedAt + AuthorizationValidity;
        requestedPayment = [Publish(new AuthorizePayment(paymentId.Value, referenceId, Amount, null, null))];
        authorizedPayment = Scenario(requestedPayment,
            Publish(new ConfirmPaymentAuthorization(paymentId.Value, captureBefore, null)));
        capturedPayment = Scenario(authorizedPayment, Publish(new CapturePayment(paymentId.Value, null)));
    }

    private SandboxPaymentGateway PaymentGateway => api.Services.GetRequiredService<SandboxPaymentGateway>();

    public class AuthorizingPayment(PaymentsApi api): PaymentsApiTests(api)
    {
        [Fact]
        public async Task AuthorizePayment_RecordsTheRequestAndAsksTheProviderForNothing_UntilTheCustomerPays()
        {
            await api.Given()
                .When(Publish(new AuthorizePayment(paymentId.Value, referenceId, Amount, null, null)))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentAuthorizationRequested(
                        paymentId.Value, referenceId, Amount, requestedAt, requestedAt + PaymentValidity)),
                    ExpectNothingPublished()
                ], ct);

            PaymentGateway.CallsFor(paymentId).ShouldBeEmpty();
        }

        [Fact]
        public Task AuthorizePayment_ChangesNothing_ForTheSameReferenceAgain() =>
            api.Given(requestedPayment)
                .When(Publish(new AuthorizePayment(paymentId.Value, referenceId, Amount, null, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact]
        public Task ConfirmPaymentAuthorization_TellsTheRequesterThePaymentIsAuthorized() =>
            api.Given(requestedPayment)
                .When(Publish(new ConfirmPaymentAuthorization(paymentId.Value, captureBefore, null)))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentAuthorized(paymentId.Value, requestedAt, captureBefore)),
                    ExpectPublished(new PaymentAuthorized(referenceId, paymentId.Value, requestedAt))
                ], ct);

        [Fact]
        public Task ConfirmPaymentAuthorization_ChangesNothing_ForAnAuthorizedPayment() =>
            api.Given(authorizedPayment)
                .When(Publish(new ConfirmPaymentAuthorization(paymentId.Value, captureBefore, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class CapturingPayment(PaymentsApi api): PaymentsApiTests(api)
    {
        [Fact]
        public async Task CapturePayment_AsksTheProviderAndTellsTheRequesterOnlyOnceTheProviderConfirmed()
        {
            await api.Given(authorizedPayment)
                .When(Publish(new CapturePayment(paymentId.Value, null)))
                .Then([
                    ExpectAppended(
                        new PaymentEvent.PaymentCaptureRequested(paymentId.Value, Amount, requestedAt),
                        new PaymentEvent.PaymentCaptured(paymentId.Value, Amount, requestedAt)),
                    ExpectPublished(
                        new ConfirmPaymentCapture(paymentId.Value, null),
                        new PaymentCaptured(referenceId, paymentId.Value, requestedAt))
                ], ct);

            PaymentGateway.CallsFor(paymentId).ShouldContain(string.Create(CultureInfo.InvariantCulture, $"capture:{Amount}"));
        }

        [Fact]
        public Task CapturePayment_FailsThePayment_WhenTheProviderRefusesTheCapture() =>
            api.Given(Scenario(authorizedPayment, ProviderRefusesTheFirstCaptureOf(paymentId)))
                .When(Publish(new CapturePayment(paymentId.Value, null)))
                .Then([
                    ExpectAppended(
                        new PaymentEvent.PaymentCaptureRequested(paymentId.Value, Amount, requestedAt),
                        new PaymentEvent.PaymentCaptureFailed(
                            paymentId.Value, CaptureFailureReason.UnexpectedError, requestedAt)),
                    ExpectPublished(
                        new FailPaymentCapture(paymentId.Value, CaptureFailureReason.UnexpectedError, null),
                        new PaymentFailed(referenceId, paymentId.Value, requestedAt))
                ], ct);
    }

    public class CancelingPayment(PaymentsApi api): PaymentsApiTests(api)
    {
        [Fact]
        public async Task CancelPayment_ReleasesTheHoldAtTheProviderWithoutTellingAnyone_ForAnAuthorizedPayment()
        {
            await api.Given(authorizedPayment)
                .When(Publish(new CancelPayment(paymentId.Value, null)))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentCanceled(paymentId.Value, requestedAt)),
                    ExpectNothingPublished()
                ], ct);

            PaymentGateway.CallsFor(paymentId).ShouldContain("cancel");
        }

        [Fact]
        public Task CancelPayment_KeepsTheCancellation_WhenTheProviderRefusesToCancel() =>
            api.Given(Scenario(authorizedPayment, ProviderRefusesEverythingAfterAuthorizing(paymentId)))
                .When(Publish(new CancelPayment(paymentId.Value, null)))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentCanceled(paymentId.Value, requestedAt)),
                    ExpectNothingPublished()
                ], ct);

        [Fact]
        public Task CancelPayment_ChangesNothing_ForACapturedPayment() =>
            api.Given(capturedPayment)
                .When(Publish(new CancelPayment(paymentId.Value, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class TimingOut(): PaymentsApiTests(new PaymentsApi()), IAsyncDisposable
    {
        public ValueTask DisposeAsync() => api.DisposeAsync();

        [Fact(Skip = "TODO: unskip once Ogooreck counts the work that a worker command, started in its own trace linked to the step, goes on to do")]
        public async Task APaymentTheCustomerNeverPaysTimesOutAndFails_OnceItsValidityPasses()
        {
            var timedOutAt = requestedAt + PaymentValidity;

            await api.Given(requestedPayment)
                .When(time.Passes(PaymentValidity))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentTimedOut(paymentId.Value, timedOutAt)),
                    ExpectPublished(
                        new TimeOutPayment(paymentId.Value, timedOutAt),
                        new PaymentFailed(referenceId, paymentId.Value, timedOutAt))
                ], ct);

            PaymentGateway.CallsFor(paymentId).ShouldContain("expire-checkout-session");
        }

        [Fact(Skip = "TODO: unskip once Ogooreck counts the work that a worker command, started in its own trace linked to the step, goes on to do")]
        public Task APaymentTimesOut_EvenWhenTheProviderRefusesToExpireTheCheckoutSession()
        {
            var timedOutAt = requestedAt + PaymentValidity;

            return api.Given(Scenario(requestedPayment, ProviderIsUnreachableFor(paymentId)))
                .When(time.Passes(PaymentValidity))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentTimedOut(paymentId.Value, timedOutAt)),
                    ExpectPublished(
                        new TimeOutPayment(paymentId.Value, timedOutAt),
                        new PaymentFailed(referenceId, paymentId.Value, timedOutAt))
                ], ct);
        }

        [Fact]
        public Task APaymentDoesNotTimeOut_BeforeItsValidityPasses() =>
            api.Given(requestedPayment)
                .When(time.Passes(PaymentValidity - TimeSpan.FromMinutes(1)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact]
        public Task ATimedOutPaymentTimesOutOnlyOnce_WhenTimePassesAgain() =>
            api.Given(Scenario(requestedPayment, time.Passes(PaymentValidity)))
                .When(time.Passes(TimeSpan.FromMinutes(1)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact]
        public Task AnAuthorizedPaymentNeverTimesOut() =>
            api.Given(authorizedPayment)
                .When(time.Passes(PaymentValidity))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class ExpiringAuthorization(): PaymentsApiTests(new PaymentsApi()), IAsyncDisposable
    {
        public ValueTask DisposeAsync() => api.DisposeAsync();

        [Fact(Skip = "TODO: unskip once Ogooreck counts the work that a worker command, started in its own trace linked to the step, goes on to do")]
        public Task AHoldThatIsNeverCapturedExpiresAndFailsThePayment_OnceItsDeadlinePasses() =>
            api.Given(authorizedPayment)
                .When(time.Passes(AuthorizationValidity))
                .Then([
                    ExpectAppended(new PaymentEvent.PaymentAuthorizationExpired(paymentId.Value, captureBefore)),
                    ExpectPublished(
                        new ExpirePaymentAuthorization(paymentId.Value, captureBefore),
                        new PaymentFailed(referenceId, paymentId.Value, captureBefore)),
                    ExpectTrace(Span(
                        "handle ConfirmPaymentAuthorization",
                        Span(
                            "handle ExpirePaymentAuthorization",
                            Span("command.handle",
                                new Dictionary<string, string>
                                {
                                    ["eventdriven.command.type"] = "ExpirePaymentAuthorization",
                                    ["eventdriven.command.status"] = "success"
                                })))),
                    ExpectCorrelatedTrace()
                ], ct);

        [Fact]
        public Task AHoldDoesNotExpire_BeforeItsDeadline() =>
            api.Given(authorizedPayment)
                .When(time.Passes(AuthorizationValidity - TimeSpan.FromMinutes(1)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact]
        public Task AnExpiredHoldExpiresOnlyOnce_WhenTimePassesAgain() =>
            api.Given(Scenario(authorizedPayment, time.Passes(AuthorizationValidity)))
                .When(time.Passes(TimeSpan.FromDays(1)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact]
        public Task ACanceledPaymentNeverExpires() =>
            api.Given(Scenario(authorizedPayment, Publish(new CancelPayment(paymentId.Value, null))))
                .When(time.Passes(AuthorizationValidity))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact]
        public Task ACapturedPaymentNeverExpires() =>
            api.Given(capturedPayment)
                .When(time.Passes(AuthorizationValidity))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

        [Fact]
        public Task CapturePayment_ChangesNothing_AfterTheHoldExpired() =>
            api.Given(Scenario(authorizedPayment, time.Passes(AuthorizationValidity)))
                .When(Publish(new CapturePayment(paymentId.Value, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class OpeningACheckoutSession(PaymentsApi api): PaymentsApiTests(api)
    {
        private static readonly TimeSpan CheckoutSessionLifetime = TimeSpan.FromMinutes(30);
        private static readonly Uri SuccessUrl = new("http://localhost/shop/orders/paid");
        private static readonly Uri CancelUrl = new("http://localhost/shop/orders/canceled");

        private TestStep CheckoutSession() =>
            CreateCheckoutSession(paymentId, referenceId, SuccessUrl, CancelUrl);

        [Fact]
        public async Task APendingPaymentOpensACheckoutSessionAtTheProvider()
        {
            var expiresAt = requestedAt + CheckoutSessionLifetime;

            await api.Given(requestedPayment)
                .When(CheckoutSession())
                .Then([
                    ExpectResponse(OK,
                        Body(new CheckoutSessionResponse(new Uri($"/sandbox/checkout/{paymentId.Tail}", UriKind.Relative), expiresAt)))
                ], ct);

            PaymentGateway.CallsFor(paymentId).ShouldBe([
                string.Create(CultureInfo.InvariantCulture,
                    $"checkout-session:{Amount}:{SuccessUrl}:{CancelUrl}:{expiresAt:O}")
            ]);
        }

        [Fact]
        public async Task AnOpenCheckoutSessionIsReturnedAgain()
        {
            await api.Given(Scenario(requestedPayment, CheckoutSession()))
                .When(CheckoutSession())
                .Then([
                    ExpectResponse(OK,
                        Body(new CheckoutSessionResponse(
                            new Uri($"/sandbox/checkout/{paymentId.Tail}", UriKind.Relative),
                            requestedAt + CheckoutSessionLifetime)))
                ], ct);

            PaymentGateway.CallsFor(paymentId).Count.ShouldBe(1);
        }

        [Fact]
        public Task ACheckoutSessionRequestedBeforeThePaymentArrivesOpensOnceThePaymentArrives() =>
            api.Given()
                .When(Request(async (client, step) =>
                {
                    var checkout = client.PostAsJsonAsync($"/payments/{paymentId.Tail}/checkout-session",
                        new CreateCheckoutSessionRequest(referenceId, SuccessUrl, CancelUrl), step.CancellationToken);
                    await api.Services.GetRequiredService<InMemoryMessageBus>().Publish(
                        [new AuthorizePayment(paymentId.Value, referenceId, Amount, null, null)],
                        step.CancellationToken);
                    return await checkout;
                }))
                .Then([
                    ExpectResponse(OK,
                        Body(new CheckoutSessionResponse(
                            new Uri($"/sandbox/checkout/{paymentId.Tail}", UriKind.Relative),
                            requestedAt + CheckoutSessionLifetime)))
                ], ct);

        [Fact]
        public Task ACheckoutSessionForAnUnknownPaymentIsNotFound() =>
            api.Given()
                .When(CheckoutSession())
                .Then([ExpectResponse(NotFound)], ct);

        [Fact]
        public Task ACheckoutSessionForAnotherReferenceIsNotFound() =>
            api.Given(requestedPayment)
                .When(CreateCheckoutSession(
                    paymentId, $"urn:ecommerce:order:{Guid.NewGuid()}", SuccessUrl, CancelUrl))
                .Then([ExpectResponse(NotFound)], ct);

        [Fact]
        public Task ACheckoutSessionForAPaymentThatIsNotPendingConflicts() =>
            api.Given(authorizedPayment)
                .When(CheckoutSession())
                .Then([ExpectResponse(Conflict)], ct);

        [Fact]
        public Task ACheckoutSessionFailsWithBadGatewayWhenTheProviderIsUnreachable() =>
            api.Given(Scenario(requestedPayment, ProviderIsUnreachableFor(paymentId)))
                .When(CheckoutSession())
                .Then([ExpectResponse(BadGateway), ExpectNothingAppended()], ct);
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
