using Core.Marten.Subscriptions.Faults;
using Core.Messaging.Faults;
using Payments.Sandbox;
using Shipments.Sandbox;
using static ECommerce.Workshop.Scenario;

namespace ECommerce.Workshop;

public class WorkshopScenario
{
    public record LiveSwitch(string Id, string Label, bool On);

    private readonly MessageFaults messageFaults;
    private readonly SubscriptionFaults subscriptionFaults;
    private readonly SandboxPaymentGateway? paymentGateway;
    private readonly SandboxWarehouse? warehouse;
    private readonly DatabaseFaults? databaseFaults;
    private volatile Scenario? scenario;

    public WorkshopScenario(
        Scenario? scenario,
        MessageFaults messageFaults,
        SubscriptionFaults subscriptionFaults,
        SandboxPaymentGateway? paymentGateway = null,
        SandboxWarehouse? warehouse = null,
        DatabaseFaults? databaseFaults = null
    )
    {
        this.scenario = scenario;
        this.messageFaults = messageFaults;
        this.subscriptionFaults = subscriptionFaults;
        this.paymentGateway = paymentGateway;
        this.warehouse = warehouse;
        this.databaseFaults = databaseFaults;

        foreach (var fault in Faults().Where(fault => fault.When != Switch.OffAtStart))
            SwitchTo(fault, true);
    }

    public Scenario? Scenario => scenario;

    public bool OffersTheSlowView => scenario?.OffersTheSlowView ?? false;

    public bool OffersTwoConsumersPerQueue => scenario?.OffersTwoConsumersPerQueue ?? false;

    public void Runs(Scenario? next)
    {
        messageFaults.SwitchOffEverything();
        subscriptionFaults.SwitchOffEverything();
        foreach (var fault in Faults())
            SwitchTo(fault, false);
        scenario = next;
        foreach (var fault in Faults().Where(fault => fault.When != Switch.OffAtStart))
            SwitchTo(fault, true);
    }

    public IReadOnlyList<LiveSwitch> Switches() =>
        Faults()
            .Where(fault => fault.When != Switch.AlwaysOn && Owns(fault))
            .Select(fault => new LiveSwitch(fault.Id, fault.Label, IsOn(fault)))
            .ToList();

    public void SwitchOn(string id) => SwitchTo(LiveFault(id), true);

    public void SwitchOff(string id) => SwitchTo(LiveFault(id), false);

    public bool IsOn(ScenarioFault fault) =>
        fault.Edge switch
        {
            OnTheBus bus => messageFaults.IsOn(bus.Fault),
            InTheStore store => subscriptionFaults.IsOn(store.Fault),
            AtThePaymentProvider provider =>
                paymentGateway?.IsOnForCustomer(provider.CustomerId, provider.Fault) ?? false,
            AtTheWarehouse place => warehouse?.IsOnForCustomer(place.CustomerId, place.Fault) ?? false,
            InTheDatabase database => databaseFaults?.IsOnForCustomer(database.CustomerId, database.Fault) ?? false,
            _ => false
        };

    private bool Owns(ScenarioFault fault) =>
        fault.Edge switch
        {
            AtThePaymentProvider => paymentGateway != null,
            AtTheWarehouse => warehouse != null,
            InTheDatabase => databaseFaults != null,
            _ => true
        };

    private void SwitchTo(ScenarioFault fault, bool on)
    {
        switch (fault.Edge)
        {
            case OnTheBus bus when on:
                messageFaults.SwitchOn(bus.Fault);
                break;
            case OnTheBus bus:
                messageFaults.SwitchOff(bus.Fault);
                break;
            case InTheStore store when on:
                subscriptionFaults.SwitchOn(store.Fault);
                break;
            case InTheStore store:
                subscriptionFaults.SwitchOff(store.Fault);
                break;
            case AtThePaymentProvider provider when on:
                paymentGateway?.SwitchOnForCustomer(provider.CustomerId, provider.Fault);
                break;
            case AtThePaymentProvider provider:
                paymentGateway?.SwitchOffForCustomer(provider.CustomerId, provider.Fault);
                break;
            case AtTheWarehouse place when on:
                warehouse?.SwitchOnForCustomer(place.CustomerId, place.Fault);
                break;
            case AtTheWarehouse place:
                warehouse?.SwitchOffForCustomer(place.CustomerId, place.Fault);
                break;
            case InTheDatabase database when on:
                databaseFaults?.SwitchOnForCustomer(database.CustomerId, database.Fault);
                break;
            case InTheDatabase database:
                databaseFaults?.SwitchOffForCustomer(database.CustomerId, database.Fault);
                break;
        }
    }

    private ScenarioFault LiveFault(string id) =>
        Faults().FirstOrDefault(fault => fault.When != Switch.AlwaysOn && fault.Id == id && Owns(fault))
        ?? throw new KeyNotFoundException($"The scenario has no fault '{id}' to switch");

    private IReadOnlyList<ScenarioFault> Faults() => scenario?.Faults ?? [];
}
