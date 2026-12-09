using System.Collections.Concurrent;
using System.Globalization;
using Core.Messaging;
using Payments.Messaging;

namespace Payments.Sandbox;

public class SandboxPaymentGateway(IMessageBus messageBus, TimeProvider timeProvider, TimeSpan authorizationHold)
    : IPaymentGateway
{
    public enum Outcome
    {
        Paid,
        Declined,
        Expired,
        UnknownCard
    }

    public enum Fault
    {
        RefuseTheFirstCapture,
        Unreachable,
        RefuseEverythingAfterAuthorizing
    }

    public record PaymentCalls(PaymentId PaymentId, IReadOnlyList<string> Calls, IReadOnlySet<Fault> Faults);

    public record Session(
        string Id,
        PaymentId PaymentId,
        double Amount,
        Uri SuccessUrl,
        Uri CancelUrl,
        DateTimeOffset ExpiresAt,
        bool Expired
    );

    private const string SuccessCard = "4242424242424242";
    private const string DeclinedCard = "4000000000000002";

    private readonly ConcurrentDictionary<string, Session> sessions = new();
    private readonly List<(PaymentId PaymentId, List<string> Calls)> calls = [];
    private readonly ConcurrentDictionary<PaymentId, HashSet<Fault>> faults = new();
    private readonly ConcurrentDictionary<string, HashSet<Fault>> customerFaults = new();

    public Task<CheckoutSession> CreateCheckoutSession(
        PaymentId paymentId,
        double amount,
        Uri successUrl,
        Uri cancelUrl,
        DateTimeOffset expiresAt,
        CancellationToken ct
    )
    {
        Record(paymentId, string.Create(CultureInfo.InvariantCulture,
            $"checkout-session:{amount}:{successUrl}:{cancelUrl}:{expiresAt:O}"));
        FailIf(paymentId, Has(paymentId, Fault.Unreachable));

        var id = paymentId.Tail;
        sessions[id] = new Session(id, paymentId, amount, successUrl, cancelUrl, expiresAt, false);

        return Task.FromResult(new CheckoutSession(new Uri($"/sandbox/checkout/{id}", UriKind.Relative), expiresAt));
    }

    public Task ExpireCheckoutSession(PaymentId paymentId, CancellationToken ct)
    {
        Record(paymentId, "expire-checkout-session");
        FailIf(paymentId, Has(paymentId, Fault.Unreachable) || Has(paymentId, Fault.RefuseEverythingAfterAuthorizing));

        foreach (var (id, session) in sessions)
            if (session.PaymentId == paymentId)
                sessions[id] = session with { Expired = true };

        return Task.CompletedTask;
    }

    public Task Capture(PaymentId paymentId, double amount, CancellationToken ct)
    {
        Record(paymentId, string.Create(CultureInfo.InvariantCulture, $"capture:{amount}"));
        FailIf(
            paymentId,
            Has(paymentId, Fault.Unreachable)
            || Has(paymentId, Fault.RefuseEverythingAfterAuthorizing)
            || Remove(FaultsFor(paymentId), Fault.RefuseTheFirstCapture)
            || OfTheCurrentCustomer(customer => Remove(customer, Fault.RefuseTheFirstCapture)));

        return messageBus.Publish([new ConfirmPaymentCapture(paymentId.Value, null)], ct);
    }

    public Task Cancel(PaymentId paymentId, CancellationToken ct)
    {
        Record(paymentId, "cancel");
        FailIf(paymentId, Has(paymentId, Fault.Unreachable) || Has(paymentId, Fault.RefuseEverythingAfterAuthorizing));

        return Task.CompletedTask;
    }

    public void SwitchOn(PaymentId paymentId, Fault fault) => Add(FaultsFor(paymentId), fault);

    public void SwitchOff(PaymentId paymentId, Fault fault) => Remove(FaultsFor(paymentId), fault);

    public void SwitchOnForCustomer(string customerId, Fault fault) => Add(FaultsOfCustomer(customerId), fault);

    public void SwitchOffForCustomer(string customerId, Fault fault) => Remove(FaultsOfCustomer(customerId), fault);

    public bool IsOnForCustomer(string customerId, Fault fault) => Contains(FaultsOfCustomer(customerId), fault);

    public IReadOnlySet<Fault> FaultsOf(PaymentId paymentId)
    {
        var paymentFaults = FaultsFor(paymentId);
        lock (paymentFaults)
            return paymentFaults.ToHashSet();
    }

    public IReadOnlyList<string> CallsFor(PaymentId paymentId)
    {
        lock (calls)
            return calls.Where(payment => payment.PaymentId == paymentId)
                .SelectMany(payment => payment.Calls)
                .ToList();
    }

    public IReadOnlyList<PaymentCalls> Payments()
    {
        lock (calls)
            return calls
                .Select(payment => new PaymentCalls(payment.PaymentId, payment.Calls.ToList(), FaultsOf(payment.PaymentId)))
                .Reverse()
                .ToList();
    }

    public Session? SessionOf(string id) => sessions.GetValueOrDefault(id);

    public async Task<Outcome> Pay(Session session, string cardNumber, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        if (session.Expired || now >= session.ExpiresAt)
            return Outcome.Expired;

        switch (string.Concat(cardNumber.Where(character => !char.IsWhiteSpace(character))))
        {
            case SuccessCard:
                await messageBus.Publish(
                    [new ConfirmPaymentAuthorization(session.PaymentId.Value, now + authorizationHold, null)], ct);
                return Outcome.Paid;
            case DeclinedCard:
                return Outcome.Declined;
            default:
                return Outcome.UnknownCard;
        }
    }

    private void Record(PaymentId paymentId, string call)
    {
        lock (calls)
        {
            var index = calls.FindIndex(payment => payment.PaymentId == paymentId);
            if (index < 0)
                calls.Add((paymentId, [call]));
            else
                calls[index].Calls.Add(call);
        }
    }

    private HashSet<Fault> FaultsFor(PaymentId paymentId) => faults.GetOrAdd(paymentId, _ => []);

    private HashSet<Fault> FaultsOfCustomer(string customerId) => customerFaults.GetOrAdd(customerId, _ => []);

    private bool OfTheCurrentCustomer(Func<HashSet<Fault>, bool> check) =>
        MessageContext.Inherit().CustomerId is { } customerId && check(FaultsOfCustomer(customerId));

    private bool Has(PaymentId paymentId, Fault fault) =>
        Contains(FaultsFor(paymentId), fault) || OfTheCurrentCustomer(customer => Contains(customer, fault));

    private static void Add(HashSet<Fault> set, Fault fault)
    {
        lock (set)
            set.Add(fault);
    }

    private static bool Remove(HashSet<Fault> set, Fault fault)
    {
        lock (set)
            return set.Remove(fault);
    }

    private static bool Contains(HashSet<Fault> set, Fault fault)
    {
        lock (set)
            return set.Contains(fault);
    }

    private static void FailIf(PaymentId paymentId, bool failing)
    {
        if (failing)
            throw new InvalidOperationException(
                $"The sandbox payment gateway refused the call for payment {paymentId}");
    }
}
