using System.Globalization;
using System.Text.Json;
using Core.Messaging;
using Payments.Messaging;
using static Payments.Messaging.PaymentEvent;

namespace Payments.Tests;

public class PaymentContractTests
{
    private static readonly string PaymentId = $"urn:ecommerce:payment:{Uuid(1)}";
    private static readonly string ReferenceId = $"urn:ecommerce:order:{Uuid(2)}";
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-01-01T12:00:00Z", CultureInfo.InvariantCulture);

    public static TheoryData<string, object> StoredEvents() => Examples(
        new PaymentAuthorizationRequested(PaymentId, ReferenceId, 129.99, At, At.AddMinutes(30)),
        new CheckoutSessionCreated(PaymentId, new Uri("https://checkout.example.com/session/1"), At.AddMinutes(30)),
        new PaymentEvent.PaymentAuthorized(PaymentId, At, At.AddDays(7)),
        new PaymentCaptureRequested(PaymentId, 129.99, At),
        new PaymentEvent.PaymentCaptured(PaymentId, 129.99, At),
        new PaymentCaptureFailed(PaymentId, CaptureFailureReason.UnexpectedError, At),
        new PaymentCanceled(PaymentId, At),
        new PaymentTimedOut(PaymentId, At),
        new PaymentAuthorizationExpired(PaymentId, At)
    );

    public static TheoryData<string, object> CommandsOnTheBus() => Examples(
        new AuthorizePayment(PaymentId, ReferenceId, 129.99, At, At.AddMinutes(30)),
        new CapturePayment(PaymentId, At),
        new CancelPayment(PaymentId, At),
        new ConfirmPaymentAuthorization(PaymentId, At.AddDays(7), At),
        new ConfirmPaymentCapture(PaymentId, At),
        new FailPaymentCapture(PaymentId, CaptureFailureReason.UnexpectedError, At),
        new TimeOutPayment(PaymentId, At),
        new ExpirePaymentAuthorization(PaymentId, At)
    );

    public static TheoryData<string, object> CommandsOnTheBusWithRequiredData() => Examples(
        new AuthorizePayment(PaymentId, ReferenceId, 129.99, null, null),
        new CapturePayment(PaymentId, null),
        new CancelPayment(PaymentId, null),
        new ConfirmPaymentAuthorization(PaymentId, At.AddDays(7), null),
        new ConfirmPaymentCapture(PaymentId, null),
        new FailPaymentCapture(PaymentId, CaptureFailureReason.UnexpectedError, null)
    );

    public static TheoryData<string, object> PublishedEvents() => Examples(
        new Messaging.PaymentAuthorized(ReferenceId, PaymentId, At),
        new Messaging.PaymentCaptured(ReferenceId, PaymentId, At),
        new PaymentFailed(ReferenceId, PaymentId, At)
    );

    [Theory]
    [MemberData(nameof(StoredEvents))]
    public Task StoredEvent_KeepsItsFormat(string name, object @event) =>
        Verify(Serialized(@event)).UseParameters(name);

    [Theory]
    [MemberData(nameof(CommandsOnTheBusWithRequiredData))]
    public Task CommandOnTheBus_KeepsItsFormatWithOnlyTheRequiredData(string name, object command) =>
        Verify(Serialized(command)).UseParameters(name);

    [Theory]
    [MemberData(nameof(CommandsOnTheBus))]
    public Task CommandOnTheBus_KeepsItsFormat(string name, object command) =>
        Verify(Serialized(command)).UseParameters(name);

    [Theory]
    [MemberData(nameof(PublishedEvents))]
    public Task PublishedEvent_KeepsItsFormat(string name, object @event) =>
        Verify(Serialized(@event)).UseParameters(name);

    private static TheoryData<string, object> Examples(params object[] messages)
    {
        var examples = new TheoryData<string, object>();
        foreach (var message in messages)
            examples.Add(message.GetType().Name, message);
        return examples;
    }

    private static string Serialized(object message) =>
        JsonSerializer.Serialize(message, message.GetType(), MessageSerializer.JsonOptions);

    private static Guid Uuid(int number) => new($"00000000-0000-0000-0000-{number:D12}");
}
