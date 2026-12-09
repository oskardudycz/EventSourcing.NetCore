using ECommerce.Workshop;
using Shouldly;
using Xunit;

namespace ECommerce.Tests.Workshop;

public class StoreFaultTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    public static TheoryData<string> AllScenarios() =>
    [
        "tools", "integration", "observability", "idempotency", "delivery-guarantees",
        "concurrency-and-consistency", "ordering", "compensation-and-deadlines", "tests",
        "incident-01", "incident-02", "incident-03", "incident-04", "incident-05", "incident-06"
    ];

    [Theory]
    [MemberData(nameof(AllScenarios))]
    public async Task EveryStoreFault_NamesASubscriptionThatHandlesItsEvent(string name)
    {
        var purchase = AnotherCustomersPurchase();

        await Shipments.Given(Completed(purchase))
            .When(DeliverPackage(purchase))
            .Then([], Ct);

        foreach (var fault in Scenarios.Named(name, Timings).Faults)
        {
            if (fault.Edge is not Scenario.InTheStore store)
                continue;

            var match = store.Fault.Match;
            var subscriptions = Shop.SubscriptionFaults.SubscriptionsHandling(
                match.Type == typeof(object) ? typeof(Orders.Messaging.OrderEvent.OrderPlaced) : match.Type);
            if (match.Subscription == null)
                subscriptions.ShouldNotBeEmpty(fault.Label);
            else
                subscriptions.ShouldContain(match.Subscription, fault.Label);
        }
    }
}
