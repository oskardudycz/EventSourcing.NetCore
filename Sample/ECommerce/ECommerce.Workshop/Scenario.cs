using Core.Marten.Subscriptions.Faults;
using Core.Messaging.Faults;
using Payments.Sandbox;
using Shipments.Sandbox;

namespace ECommerce.Workshop;

public record Scenario(
    string Name,
    IReadOnlyList<Scenario.NamedCustomer> Customers,
    IReadOnlyList<Scenario.ScenarioFault> Faults,
    bool OffersTheSlowView = false,
    bool OffersTwoConsumersPerQueue = false,
    bool RollsBackAppends = false
)
{
    public Scenario OfferingTheSlowView() => this with { OffersTheSlowView = true };

    public Scenario OfferingTwoConsumersPerQueue() => this with { OffersTwoConsumersPerQueue = true };

    public Scenario RollingBackAnAppendEveryMinute() => this with { RollsBackAppends = true };

    public enum Plays
    {
        BuysPaysAndGetsThePackageSent,
        BuysAndPays,
        CancelsAndThenPays,
        CancelsRightAfterCheckout,
        BuysPaysAndGetsThePackageSentAndDeliveredAtOnce,
        PaysAgainAfterTheCaptureFailed
    }

    public record NamedCustomer(string Name, Guid Id, TimeSpan Moment, TimeSpan? BuysAgainEvery, Plays Plays)
    {
        public static NamedCustomer Of(string name, string id, TimeSpan moment, Plays plays) =>
            new(name, Guid.Parse(id), moment, null, plays);

        public NamedCustomer BuyingAgainEvery(TimeSpan interval) => this with { BuysAgainEvery = interval };
    }

    public enum Switch
    {
        AlwaysOn,
        OnAtStart,
        OffAtStart
    }

    public abstract record Edge;

    public record OnTheBus(MessageFaults.Fault Fault): Edge;

    public record InTheStore(SubscriptionFaults.Fault Fault): Edge;

    public record AtThePaymentProvider(string CustomerId, SandboxPaymentGateway.Fault Fault): Edge;

    public record AtTheWarehouse(string CustomerId, SandboxWarehouse.Fault Fault): Edge;

    public record InTheDatabase(string CustomerId, DatabaseFaults.Fault Fault): Edge;

    public record ScenarioFault(string Id, string Label, Switch When, Edge Edge)
    {
        public string? CustomerId =>
            Edge switch
            {
                OnTheBus bus => bus.Fault.Match.CustomerId,
                InTheStore store => store.Fault.Match.CustomerId,
                AtThePaymentProvider provider => provider.CustomerId,
                AtTheWarehouse warehouse => warehouse.CustomerId,
                InTheDatabase database => database.CustomerId,
                _ => throw new ArgumentOutOfRangeException(nameof(Edge), Edge, "Unknown edge")
            };
    }

    public NamedCustomer? Customer(string name) => Customers.FirstOrDefault(customer => customer.Name == name);
}
