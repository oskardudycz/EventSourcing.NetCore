using Payments.Authorization;
using Payments.Messaging;
using Shouldly;
using Xunit;
using static Payments.Messaging.PaymentEvent;

namespace Payments.Api.Tests.Authorization;

public class PendingPaymentsTests(TestPostgres postgres): IAsyncDisposable
{
    private const double Amount = 62.5;

    private readonly PaymentsStore store = new(postgres);
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private PaymentId PaymentId => PaymentId.DerivedFrom(referenceId);
    private readonly DateTimeOffset requestedAt = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    private DateTimeOffset TimesOutAt => requestedAt.AddMinutes(15);
    private DateTimeOffset CaptureBefore => requestedAt.AddDays(7);

    private PendingPayments PendingPayments => new(store.Store);

    [Fact]
    public async Task RequestedAuthorizationTimesOutAtTheDeadlineThePaymentGave()
    {
        await Request();

        (await PendingPayments.TimedOutAt(TimesOutAt, ct)).Count(id => id == PaymentId).ShouldBe(1);
        (await PendingPayments.TimedOutAt(TimesOutAt.AddMinutes(-1), ct)).ShouldNotContain(PaymentId);
    }

    [Fact]
    public async Task GrantedAuthorizationStopsWaiting()
    {
        await Request();

        await store.Append(PaymentId.Value, new PaymentEvent.PaymentAuthorized(PaymentId.Value, requestedAt, CaptureBefore));

        (await PendingPayments.TimedOutAt(TimesOutAt, ct)).ShouldNotContain(PaymentId);
    }

    [Fact]
    public async Task TimedOutAuthorizationStopsWaiting()
    {
        await Request();

        await store.Append(PaymentId.Value, new PaymentTimedOut(PaymentId.Value, requestedAt.AddMinutes(10)));

        (await PendingPayments.TimedOutAt(TimesOutAt.AddMinutes(20), ct)).ShouldNotContain(PaymentId);
    }

    [Fact]
    public async Task EventsDeliveredTwiceLeaveASinglePaymentWaiting()
    {
        await Request();
        await Request();

        (await PendingPayments.TimedOutAt(TimesOutAt, ct)).Count(id => id == PaymentId).ShouldBe(1);

        var authorized = new PaymentEvent.PaymentAuthorized(PaymentId.Value, requestedAt, CaptureBefore);
        await store.Append(PaymentId.Value, authorized);
        await store.Append(PaymentId.Value, authorized);

        (await PendingPayments.TimedOutAt(TimesOutAt, ct)).ShouldNotContain(PaymentId);
    }

    public ValueTask DisposeAsync() => store.DisposeAsync();

    private Task Request() =>
        store.Append(PaymentId.Value,
            new PaymentAuthorizationRequested(PaymentId.Value, referenceId, Amount, requestedAt, TimesOutAt));
}
