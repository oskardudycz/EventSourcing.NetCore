using Core.Ids;
using Ogooreck.API;
using Shouldly;
using Xunit;

namespace ECommerce.Tests.Workshop;

public class IntegrationScenarioTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    private static readonly string[] Channels =
    [
        "shopping_carts-external",
        "orders-internal",
        "payments-requests",
        "payments-responses",
        "payments-internal",
        "shipments-requests",
        "shipments-responses",
        "shipments-internal"
    ];

    private TestStep WorkshopRuns => TheWorkshopRuns("integration");

    [Fact]
    public async Task APurchasesPrivateEvents_StayInTheStoreAndItsPublicEventsGoToTheOrdersQueueByTheOrdersRoutingKey()
    {
        var purchase = AnotherCustomersPurchase();

        await Shipments.Given([WorkshopRuns, .. Paid(purchase)])
            .When(SendPackage(purchase))
            .Then([], Ct);

        foreach (var type in new[] { "PaymentAuthorizationRequested", "PaymentAuthorized", "PaymentCaptured" })
            TypesOf(await EventsOf(purchase)).ShouldContain(type);
        var answers = RecordsAbout("payments-responses", purchase.OrderId.Tail);
        answers.Select(record => Header(record, "__TypeId__"))
            .ShouldBe(["payments:payment_authorized:v1", "payments:payment_captured:v1"], ignoreOrder: true);
        answers.ShouldAllBe(record => record.Message.Key == Urns.RoutingKeyOf(purchase.OrderId.Value));
        (Handlings(purchase, "PaymentAuthorized", "orders-payments-responses").Count +
         Handlings(purchase, "PaymentCaptured", "orders-payments-responses").Count).ShouldBe(2);
        foreach (var channel in Channels)
            RecordsOf(channel).Select(record => Header(record, "__TypeId__"))
                .ShouldNotContain(type => IsPrivateEvent(type), $"types published on {channel}");
    }

    private static bool IsPrivateEvent(string? type) =>
        type != null && type.Contains("Event+") && !type.Contains("ExternalEvent+");
}
