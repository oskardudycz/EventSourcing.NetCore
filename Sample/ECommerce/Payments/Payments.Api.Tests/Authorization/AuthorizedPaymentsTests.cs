using Payments.Authorization;
using Payments.Messaging;
using Shouldly;
using Xunit;
using static Payments.Messaging.PaymentEvent;

namespace Payments.Api.Tests.Authorization;

public class AuthorizedPaymentsTests(TestPostgres postgres): IAsyncDisposable
{
    private const double Amount = 62.5;

    private readonly PaymentsStore store = new(postgres);
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private PaymentId PaymentId => PaymentId.DerivedFrom(referenceId);
    private readonly DateTimeOffset authorizedAt = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    private DateTimeOffset CaptureBefore => authorizedAt.AddDays(7);

    private AuthorizedPayments AuthorizedPayments => new(store.Store);

    [Fact]
    public async Task HoldIsExpiredOnceItsDeadlineIsReached()
    {
        await Authorize();

        (await AuthorizedPayments.ExpiredAt(CaptureBefore.AddDays(-1), ct)).ShouldNotContain(PaymentId);
        (await AuthorizedPayments.ExpiredAt(CaptureBefore, ct)).Count(id => id == PaymentId).ShouldBe(1);
        (await AuthorizedPayments.ExpiredAt(CaptureBefore.AddDays(1), ct)).Count(id => id == PaymentId).ShouldBe(1);
    }

    [Fact]
    public async Task HoldWithARequestedCaptureIsNoLongerWatched()
    {
        await Authorize();

        await store.Append(PaymentId.Value, new PaymentCaptureRequested(PaymentId.Value, Amount, authorizedAt));

        (await AuthorizedPayments.ExpiredAt(CaptureBefore.AddDays(1), ct)).ShouldNotContain(PaymentId);
    }

    [Fact]
    public async Task VoidedHoldIsNoLongerWatched()
    {
        await Authorize();

        await store.Append(PaymentId.Value, new PaymentCanceled(PaymentId.Value, authorizedAt));

        (await AuthorizedPayments.ExpiredAt(CaptureBefore.AddDays(1), ct)).ShouldNotContain(PaymentId);
    }

    [Fact]
    public async Task ExpiredHoldIsNoLongerWatched()
    {
        await Authorize();

        await store.Append(PaymentId.Value, new PaymentAuthorizationExpired(PaymentId.Value, CaptureBefore));

        (await AuthorizedPayments.ExpiredAt(CaptureBefore.AddDays(1), ct)).ShouldNotContain(PaymentId);
    }

    [Fact]
    public async Task EventsDeliveredTwiceLeaveASingleHoldWatched()
    {
        await Authorize();
        await Authorize();

        (await AuthorizedPayments.ExpiredAt(CaptureBefore, ct)).Count(id => id == PaymentId).ShouldBe(1);

        var captureRequested = new PaymentCaptureRequested(PaymentId.Value, Amount, authorizedAt);
        await store.Append(PaymentId.Value, captureRequested);
        await store.Append(PaymentId.Value, captureRequested);

        (await AuthorizedPayments.ExpiredAt(CaptureBefore, ct)).ShouldNotContain(PaymentId);
    }

    public ValueTask DisposeAsync() => store.DisposeAsync();

    private Task Authorize() =>
        store.Append(PaymentId.Value, new PaymentEvent.PaymentAuthorized(PaymentId.Value, authorizedAt, CaptureBefore));
}
