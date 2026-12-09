using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Purchase.OrderRequests;
using static Ogooreck.API.ApiSpecification;
using SandboxWarehouse = Shipments.Sandbox.SandboxWarehouse;

namespace ECommerce.Tests.Workshop;

public class DeliveryGuaranteesScenarioTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Dan = Customer("delivery-guarantees", "Dan");
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Eva = Customer("delivery-guarantees", "Eva");
    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Finn = Customer("delivery-guarantees", "Finn");
    private static readonly TimeSpan ViewsFallingBehindFires = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan ViewsFallingBehindResolves = TimeSpan.FromMinutes(2);

    private static readonly Dictionary<string, string> ShoppingCartsExternal =
        new() { ["eventdriven_subscription_name"] = "shopping-carts-external" };

    private TestStep WorkshopRuns => TheWorkshopRuns("delivery-guarantees");

    private SandboxWarehouse Warehouse => Shipments.Services.GetRequiredService<SandboxWarehouse>();

    [Fact]
    public async Task DansAuthorization_IsPublishedTwiceAndAbsorbed()
    {
        var dansPurchase = await PurchaseOf(Dan);

        await Payments.Given([WorkshopRuns, .. WaitingForThePayment(dansPurchase)])
            .When(PayOnTheCheckoutPage(dansPurchase.PaymentId))
            .Then([], Ct);

        SpansOf(dansPurchase)
            .Where(span => span.DisplayName == "forward PaymentExternalEventForwarder")
            .ShouldContain(span => span.Status == System.Diagnostics.ActivityStatusCode.Error);
        var messageIds = AnswersAbout(dansPurchase, "payments-responses")
            .Where(record => Header(record, "__TypeId__")!.EndsWith("payment_authorized:v1"))
            .Select(record => Header(record, "messageId"))
            .ToList();
        messageIds.Count.ShouldBe(2);
        messageIds[0].ShouldBe(messageIds[1]);
        SpansOf(dansPurchase)
            .Where(span => span.DisplayName == "forward PaymentExternalEventForwarder")
            .Count(span => HandledEventOf(span) == "PaymentAuthorized")
            .ShouldBe(2);
        CommandsHandled(dansPurchase.OrderStream, "RecordOrderPaymentAuthorization")
            .ShouldBe([("2", "4"), ("4", "4")]);
    }

    [Fact]
    public async Task Orders_WaitInTheStoreWhileTheBrokerIsUnreachable()
    {
        var waitingPurchase = AnotherCustomersPurchase();
        var purchaseDuringTheOutage = AnotherCustomersPurchase();
        Dictionary<string, long>? checkpointsBefore = null;

        await Carts.Given([
                WorkshopRuns, .. WaitingForThePayment(waitingPurchase), SwitchFault("broker-unreachable", true),
                .. Cart(purchaseDuringTheOutage)
            ])
            .When(CheckOut(purchaseDuringTheOutage))
            .Then([ExpectResponse(Accepted), ExpectConsumerFailure()], Ct);

        checkpointsBefore = await ForwarderCheckpoints();
        (await EventsOf(purchaseDuringTheOutage, "ShoppingCartCheckedOut")).Count.ShouldBe(1);
        await Apps.Grafana.ExpectAlertRuleFiring("Views falling behind", ShoppingCartsExternal,
            ViewsFallingBehindFires, Ct);
        (await ForwarderCheckpoints()).ShouldBe(checkpointsBefore, "the forwarders' checkpoints during the outage");
        (await EventsOf(purchaseDuringTheOutage, "OrderPlaced")).ShouldBeEmpty();

        await Payments.Given()
            .When(Attempt(PayOnTheCheckoutPage(waitingPurchase.PaymentId)))
            .Then([ExpectResponse(InternalServerError), ExpectConsumerFailure()], Ct);
        FailedSpans.SelectMany(ExceptionsOf).ShouldContain(exception =>
            exception.Contains("The message broker is unreachable"));

        await Carts.Given()
            .When(WorkshopRequests.SwitchFault("broker-unreachable", false))
            .Then([], Ct);
        (await EventsOf(purchaseDuringTheOutage, "OrderPlaced")).Count.ShouldBe(1);
        (await ForwarderCheckpoints())["carts:shopping-carts-external:All"]
            .ShouldBeGreaterThan(checkpointsBefore["carts:shopping-carts-external:All"]);
        await Apps.Grafana.ExpectAlertRuleNotFiring("Views falling behind", ShoppingCartsExternal,
            ViewsFallingBehindResolves, Ct);
    }

    [Fact]
    public async Task EvasReservation_EndsInTheDeadLetterAndContinuesAfterReplay()
    {
        var evasPurchase = await PurchaseOf(Eva);

        await Carts.Given([WorkshopRuns, .. Cart(evasPurchase)])
            .When(CheckOut(evasPurchase))
            .Then([
                ExpectMetric("messaging.dead_lettered",
                    new Dictionary<string, string> { ["messaging.destination.name"] = "shipments-requests" }, 1)
            ], Ct);

        var reservation = PublishedFor<Orders.Messaging.ReserveStock>(evasPurchase);
        Warehouse.RequestsFor(evasPurchase.ShipmentId).Count(request => request.StartsWith("stock-check:"))
            .ShouldBe(3);
        AnswersAbout(evasPurchase, "shipments-requests-dlt").ShouldHaveSingleItem()
            .Message.Headers.TryGetLastBytes("kafka_dlt-exception-message", out _).ShouldBeTrue();
        await Apps.Grafana.ExpectAlertRuleFiring("Dead letters", Ct);

        await Payments.Given(On(Orders, PayNow(evasPurchase)))
            .When(PayOnTheCheckoutPage(evasPurchase.PaymentId))
            .Then([], Ct);
        (await ProgressOf(evasPurchase)).ShouldBe("Processing");

        await Orders.Given(SwitchFault("eva-stock-check-fails", false))
            .When(Publish(reservation))
            .Then([], Ct);
        (await EventsOf(evasPurchase, "OrderConfirmed")).Count.ShouldBe(1);
    }

    [Fact]
    public async Task FinnsTooLongTrackingNumber_IsDeadLetteredAndTheOrderStatusesGoOn()
    {
        var finnsPurchase = await PurchaseOf(Finn);
        var laterPurchase = AnotherCustomersPurchase();

        await Shipments.Given([WorkshopRuns, SwitchFault("finn-too-long-tracking-numbers", true), .. Paid(finnsPurchase)])
            .When(SendPackage(finnsPurchase))
            .Then([], Ct);

        (await DeadLettersOf("order-statuses")).ShouldContain(deadLetter =>
            ((string)deadLetter["data"]!).Contains("value too long for type character varying(255)"));
        await Apps.Grafana.ExpectAlertRuleFiring("Dead letters", Ct);

        await Orders.Given(CheckedOut(laterPurchase))
            .When(GetOrderStatus(laterPurchase.CustomerId, laterPurchase.OrderId))
            .Then([ExpectResponse(OK)], Ct);
    }

    private async Task<Dictionary<string, long>> ForwarderCheckpoints()
    {
        var checkpoints = new Dictionary<string, long>();
        foreach (var (module, app) in new[]
                 {
                     ("carts", Carts.Services), ("payments", Payments.Services), ("shipments", Shipments.Services)
                 })
            foreach (var (name, position) in await CheckpointsOf(app))
                if (name.EndsWith(":All") && !name.StartsWith("HighWater"))
                    checkpoints[$"{module}:{name}"] = position;
        return checkpoints;
    }

    private async Task<string?> ProgressOf(Purchase purchase) =>
        (await Stored(
            $"select coalesce(data->>'Progress', data->>'progress') as progress from {SchemaOf(Orders.Services)}.mt_doc_orderstatusdocument where id = $1",
            purchase.OrderStream)).Single()["progress"] as string;

    private IReadOnlyList<Confluent.Kafka.ConsumeResult<string, byte[]>> AnswersAbout(Purchase purchase, string topic) =>
        RecordsOf(topic)
            .Where(record => record.Message.Timestamp.UtcDateTime >= StartedAt.UtcDateTime)
            .Where(record => Encoding.UTF8.GetString(record.Message.Value).Contains(purchase.OrderId.Tail))
            .ToList();

    private string HandledEventOf(System.Diagnostics.Activity span) =>
        Spans.Where(parent => parent.SpanId == span.ParentSpanId)
            .Select(parent => parent.DisplayName.Replace("handle ", ""))
            .FirstOrDefault() ?? "";
}
