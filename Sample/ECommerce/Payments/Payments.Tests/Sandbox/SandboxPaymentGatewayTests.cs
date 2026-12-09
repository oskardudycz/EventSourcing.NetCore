using System.Globalization;
using Core.Messaging;
using Core.Testing.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Payments.Messaging;
using Shouldly;
using static Payments.Sandbox.SandboxPaymentGateway.Fault;
using SandboxPaymentGateway = Payments.Sandbox.SandboxPaymentGateway;

namespace Payments.Tests.Sandbox;

public class SandboxPaymentGatewayTests: IAsyncDisposable
{
    private static readonly TimeSpan AuthorizationHold = TimeSpan.FromDays(7);
    private const string CardThatPays = "4242 4242 4242 4242";

    private readonly DateTimeOffset now = DateTimeOffset.Parse("2026-11-28T10:00:00Z", CultureInfo.InvariantCulture);
    private readonly MessageCatcher published = new();
    private readonly ServiceProvider messaging;
    private readonly SandboxPaymentGateway sandbox;
    private readonly string customer = Guid.NewGuid().ToString();
    private readonly string otherCustomer = Guid.NewGuid().ToString();
    private readonly PaymentId paymentId = new($"urn:ecommerce:payment:{Guid.NewGuid()}");
    private readonly PaymentId otherPaymentId = new($"urn:ecommerce:payment:{Guid.NewGuid()}");
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    public SandboxPaymentGatewayTests()
    {
        messaging = new ServiceCollection()
            .AddPaymentsMessaging()
            .AddMessageHandler<ConfirmPaymentCapture>(published.Catch)
            .AddMessageHandler<ConfirmPaymentAuthorization>(published.Catch)
            .AddMessageBus(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Messaging:Bus"] = "in-memory" })
                .Build())
            .BuildServiceProvider();
        sandbox = new SandboxPaymentGateway(
            messaging.GetRequiredService<IMessageBus>(), new FakeTimeProvider(now), AuthorizationHold);
    }

    [Fact]
    public async Task RefusingTheFirstCapture_RefusesOnlyThatPaymentsFirstCapture()
    {
        sandbox.SwitchOn(paymentId, RefuseTheFirstCapture);

        await Should.ThrowAsync<InvalidOperationException>(() => sandbox.Capture(paymentId, 10, ct));
        await sandbox.Capture(paymentId, 10, ct);
        await sandbox.Capture(otherPaymentId, 10, ct);

        published.ShouldReceiveMessages(
            new ConfirmPaymentCapture(paymentId.Value, null), new ConfirmPaymentCapture(otherPaymentId.Value, null));
        sandbox.FaultsOf(paymentId).ShouldBeEmpty();
    }

    [Fact]
    public async Task RefusingTheFirstCaptureOfACustomer_RefusesOnlyTheFirstCaptureMadeForThatCustomer()
    {
        sandbox.SwitchOnForCustomer(customer, RefuseTheFirstCapture);

        await Should.ThrowAsync<InvalidOperationException>(() => CaptureFor(customer, paymentId));
        await CaptureFor(otherCustomer, otherPaymentId);
        await CaptureFor(customer, paymentId);

        published.ShouldReceiveMessages(
            new ConfirmPaymentCapture(otherPaymentId.Value, null), new ConfirmPaymentCapture(paymentId.Value, null));
        sandbox.IsOnForCustomer(customer, RefuseTheFirstCapture).ShouldBeFalse();
    }

    [Fact]
    public async Task ACustomersFaultSwitchedOff_StopsFailingTheirCalls()
    {
        sandbox.SwitchOnForCustomer(customer, Unreachable);
        sandbox.SwitchOffForCustomer(customer, Unreachable);

        await CaptureFor(customer, paymentId);

        published.ShouldReceiveMessages(new ConfirmPaymentCapture(paymentId.Value, null));
    }

    [Fact]
    public async Task AnUnreachablePayment_FailsItsCalls()
    {
        sandbox.SwitchOn(paymentId, Unreachable);

        await Should.ThrowAsync<InvalidOperationException>(() => OpenCheckoutSession(paymentId));
        await Should.ThrowAsync<InvalidOperationException>(() => sandbox.ExpireCheckoutSession(paymentId, ct));
        await Should.ThrowAsync<InvalidOperationException>(() => sandbox.Capture(paymentId, 10, ct));
        await Should.ThrowAsync<InvalidOperationException>(() => sandbox.Cancel(paymentId, ct));
        await OpenCheckoutSession(otherPaymentId);
        await sandbox.ExpireCheckoutSession(otherPaymentId, ct);
        await sandbox.Capture(otherPaymentId, 10, ct);
        await sandbox.Cancel(otherPaymentId, ct);

        published.ShouldReceiveMessages(new ConfirmPaymentCapture(otherPaymentId.Value, null));
    }

    [Fact]
    public async Task RefusingEverythingAfterAuthorizing_FailsTheCapture()
    {
        sandbox.SwitchOn(paymentId, RefuseEverythingAfterAuthorizing);
        var session = await OpenCheckoutSession(paymentId);

        var outcome = await sandbox.Pay(SessionOf(session), CardThatPays, ct);

        outcome.ShouldBe(SandboxPaymentGateway.Outcome.Paid);
        await Should.ThrowAsync<InvalidOperationException>(() => sandbox.Capture(paymentId, 10, ct));
        await Should.ThrowAsync<InvalidOperationException>(() => sandbox.Cancel(paymentId, ct));
        await Should.ThrowAsync<InvalidOperationException>(() => sandbox.ExpireCheckoutSession(paymentId, ct));
        await sandbox.Capture(otherPaymentId, 10, ct);
        published.ShouldReceiveMessages(
            new ConfirmPaymentAuthorization(paymentId.Value, now + AuthorizationHold, null),
            new ConfirmPaymentCapture(otherPaymentId.Value, null));
    }

    [Fact]
    public async Task SwitchingAFaultOff_RestoresTheNormalAnswer()
    {
        sandbox.SwitchOn(paymentId, Unreachable);
        sandbox.SwitchOff(paymentId, Unreachable);

        await sandbox.Capture(paymentId, 10, ct);

        published.ShouldReceiveMessages(new ConfirmPaymentCapture(paymentId.Value, null));
    }

    [Fact]
    public async Task TheCheckoutSessionId_IsDerivedFromThePaymentId()
    {
        var session = await OpenCheckoutSession(paymentId);

        session.Url.ShouldBe(new Uri($"/sandbox/checkout/{paymentId.Tail}", UriKind.Relative));
        sandbox.SessionOf(paymentId.Tail).ShouldNotBeNull().PaymentId.ShouldBe(paymentId);
    }

    [Fact]
    public async Task TheSandbox_RecordsEachCallOfAPayment()
    {
        await OpenCheckoutSession(paymentId);
        await sandbox.Capture(paymentId, 10, ct);
        await sandbox.Cancel(paymentId, ct);
        await sandbox.Capture(otherPaymentId, 20, ct);

        sandbox.CallsFor(paymentId).ShouldBe([
            string.Create(CultureInfo.InvariantCulture, $"checkout-session:25:/paid:/canceled:{now.AddMinutes(30):O}"),
            "capture:10",
            "cancel"
        ]);
        sandbox.CallsFor(otherPaymentId).ShouldBe(["capture:20"]);
    }

    public ValueTask DisposeAsync() => messaging.DisposeAsync();

    private Task<CheckoutSession> OpenCheckoutSession(PaymentId payment) =>
        sandbox.CreateCheckoutSession(
            payment, 25, new Uri("/paid", UriKind.Relative), new Uri("/canceled", UriKind.Relative),
            now.AddMinutes(30), ct);

    private SandboxPaymentGateway.Session SessionOf(CheckoutSession session) =>
        sandbox.SessionOf(session.Url.OriginalString.Split('/')[^1])!;

    private async Task CaptureFor(string customerId, PaymentId payment)
    {
        using var _ = MessageContext.ForCustomer(customerId);
        await sandbox.Capture(payment, 10, ct);
    }
}
