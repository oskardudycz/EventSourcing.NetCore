using Microsoft.Extensions.Options;
using Payments.Messaging;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;

namespace Payments.Api.Tests.Authorization;

public class ScheduledWorkersTests: IAsyncDisposable
{
    private static readonly TimeSpan PaymentValidity = TimeSpan.FromHours(24);

    private readonly PaymentsApi api = PaymentsApi.WithScheduledWorkers();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public Task APaymentTheCustomerNeverPays_TimesOutOnTheWorkersOwnSchedule()
    {
        var paymentId = PaymentId.DerivedFrom(referenceId);

        return api.Given(
                Publish(new AuthorizePayment(paymentId.Value, referenceId, 62.5, null, null)),
                Action(_ =>
                {
                    api.AppClock.Advance(PaymentValidity);
                    return Task.CompletedTask;
                }))
            .When(Eventually(Get("/sandbox/payments")))
            .Then([ExpectResponse(OK, HtmlContaining(paymentId.Tail, "expire-checkout-session"))], ct);
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:01:00")]
    public void StartingWithScheduledWorkersAndNoPositiveInterval_FailsNamingTheSetting(string interval)
    {
        using var factory = new PaymentsApplicationFactory(scheduledWorkers: true, workersInterval: interval);

        Should.Throw<OptionsValidationException>(() => factory.CreateClient())
            .Message.ShouldContain("Workers:Interval");
    }
}
