using Payments.External;
using Payments.Messaging;
using Shouldly;
using Xunit;
using static Payments.Messaging.PaymentEvent;

namespace Payments.Api.Tests.External;

public class PaymentSummariesTests(TestPostgres postgres): IAsyncDisposable
{
    private const double Amount = 62.5;

    private readonly PaymentsStore store = new(postgres);
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private PaymentId PaymentId => PaymentId.DerivedFrom(referenceId);
    private readonly DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    private PaymentSummaries Summaries => new(store.Store);

    [Fact]
    public async Task RequestedAuthorizationIsSummarizedWithTheReference()
    {
        await Request();

        var summary = await Summaries.Get(PaymentId, ct);

        summary.ShouldNotBeNull().ReferenceId.ShouldBe(referenceId);
    }

    [Fact]
    public async Task OnlyTheRequestIsSummarizedBecauseNothingLaterChangesTheReference()
    {
        await Request();

        await store.Append(PaymentId.Value,
            new PaymentEvent.PaymentAuthorized(PaymentId.Value, now, now.AddDays(7)),
            new PaymentCaptureRequested(PaymentId.Value, Amount, now),
            new PaymentEvent.PaymentCaptured(PaymentId.Value, Amount, now));

        (await Summaries.Get(PaymentId, ct)).ShouldBe(new PaymentSummary(PaymentId.Value, referenceId));
    }

    [Fact]
    public async Task SummaryOfAPaymentThatWasNeverRequestedIsNotThere() =>
        (await Summaries.Get(PaymentId, ct)).ShouldBeNull();

    public ValueTask DisposeAsync() => store.DisposeAsync();

    private Task Request() =>
        store.Append(PaymentId.Value,
            new PaymentAuthorizationRequested(PaymentId.Value, referenceId, Amount, now, now.AddMinutes(15)));
}
