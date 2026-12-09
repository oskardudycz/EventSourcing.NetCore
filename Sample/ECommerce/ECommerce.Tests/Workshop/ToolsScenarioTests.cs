using System.Text;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Purchase.OrderRequests;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests.Workshop;

public class ToolsScenarioTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    private static readonly string[] Channels =
        ["orders-internal", "payments-requests", "payments-responses", "shipments-requests", "shipments-responses"];

    private TestStep WorkshopRuns => TheWorkshopRuns("tools");

    [Fact(Skip = "TODO: needs On(otherApp, step) from Ogooreck 1.6.4, so the steps on the other apps run in the same test run")]
    public async Task APurchase_ShowsInEveryStore()
    {
        var purchase = AnotherCustomersPurchase();

        await Shipments.Given([WorkshopRuns, .. Paid(purchase)])
            .When(SendPackage(purchase))
            .Then([
                ExpectMetric("eventdriven.event.appending.count",
                    new Dictionary<string, string> { ["eventdriven.event.type"] = "OrderCompleted" }, 1)
            ], Ct);

        SpansOf(purchase).ShouldContain(span => Attribute(span, "eventdriven.stream.name") == purchase.OrderStream);
        (await EventsOf(purchase)).Select(@event => @event.StreamId).Distinct().ShouldBe(purchase.Streams,
            ignoreOrder: true);
        foreach (var view in new[] { "mt_doc_orderstatusdocument", "mt_doc_customerorderdocument" })
            (await Stored($"select id from {SchemaOf(Orders.Services)}.{view} where id = $1", purchase.OrderStream))
                .Count.ShouldBe(1, $"the order in the view {view}");
        (await CheckpointsOf(Orders.Services)).Keys.ShouldContain("order-statuses:All");
        (await CheckpointsOf(Payments.Services)).Keys.ShouldContain("MartenEventPublisher:All");
        (await CheckpointsOf(Shipments.Services)).Keys.ShouldContain("MartenEventPublisher:All");
        foreach (var channel in Channels)
            RecordsOf(channel).ShouldContain(
                record => Encoding.UTF8.GetString(record.Message.Value).Contains(purchase.OrderId.Tail),
                $"messages of the purchase on {channel}");

        await Orders.Given()
            .When(GetOrderStatus(purchase.CustomerId, purchase.OrderId))
            .Then([ExpectResponse(OK, Body(new { progress = "Completed", carrier = "Sandbox Express" }))], Ct);
    }
}
