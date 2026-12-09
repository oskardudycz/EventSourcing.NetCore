using Core.Marten.Subscriptions;
using Core.Marten.Subscriptions.Faults;
using Core.Messaging.Faults;
using Payments.Messaging;
using Payments.Sandbox;
using Shipments.Messaging;
using Shipments.Sandbox;
using static ECommerce.Workshop.Scenario;
using static ECommerce.Workshop.Scenario.Plays;
using static ECommerce.Workshop.Scenario.Switch;

namespace ECommerce.Workshop;

public static class Scenarios
{
    private static readonly TimeSpan First = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan Third = TimeSpan.FromMinutes(3);

    private static readonly NamedCustomer Ben =
        NamedCustomer.Of("Ben", "de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1", First, BuysPaysAndGetsThePackageSent);

    private static readonly NamedCustomer Chloe =
        NamedCustomer.Of("Chloe", "38175f0f-7049-4aba-8680-f257beb0ac19", First, BuysPaysAndGetsThePackageSent);

    private static readonly NamedCustomer Dan =
        NamedCustomer.Of("Dan", "91f764fc-d6d1-4d77-8778-cea8806936de", First, BuysPaysAndGetsThePackageSent);

    private static readonly NamedCustomer Eva =
        NamedCustomer.Of("Eva", "3226d3c1-81d0-41bf-b7af-72f0adbfef2b", Second, BuysAndPays);

    private static readonly NamedCustomer Finn =
        NamedCustomer.Of("Finn", "d71184be-e623-4535-a812-00c73266270d", Third, BuysPaysAndGetsThePackageSent)
            .BuyingAgainEvery(TimeSpan.FromMinutes(2));

    private static readonly NamedCustomer Gaby =
        NamedCustomer.Of("Gaby", "b6f6dfed-a0fc-4fb6-aaad-599ecb433e33", First, BuysPaysAndGetsThePackageSent);

    private static readonly NamedCustomer Hugo =
        NamedCustomer.Of("Hugo", "b771d6a4-b683-4363-ab75-ae7b91f6ee07", Second, CancelsAndThenPays);

    private static readonly NamedCustomer Ivy =
        NamedCustomer.Of("Ivy", "ff6931a0-ff53-4a19-bd5d-fa442a513694", TimeSpan.FromMinutes(2),
            CancelsRightAfterCheckout);

    private static readonly NamedCustomer Igor =
        NamedCustomer.Of("Igor", "6594af4d-f9bc-458b-ae0b-c8de908216fd", Third,
                BuysPaysAndGetsThePackageSentAndDeliveredAtOnce)
            .BuyingAgainEvery(TimeSpan.FromMinutes(2));

    private static readonly NamedCustomer Jan =
        NamedCustomer.Of("Jan", "010a7697-6b41-40a7-a9e3-068fc7493659", First, PaysAgainAfterTheCaptureFailed);

    private static readonly NamedCustomer Jo =
        NamedCustomer.Of("Jo", "61e49aa7-8973-4246-b423-213ff5fd54f0", TimeSpan.FromMinutes(1),
            BuysPaysAndGetsThePackageSent);

    private static readonly NamedCustomer Kim =
        NamedCustomer.Of("Kim", "9029ded1-e860-4ddc-8282-8781e931659e", Second, BuysAndPays);

    private static readonly NamedCustomer Mia =
        NamedCustomer.Of("Mia", "29179c4f-3199-4c7e-ad76-721b83dba80d", First, BuysPaysAndGetsThePackageSent);

    private static readonly NamedCustomer Noah =
        NamedCustomer.Of("Noah", "fcdeb9f9-aa91-4343-b793-0c987cc76263", First, BuysPaysAndGetsThePackageSent);

    private static readonly NamedCustomer Olga =
        NamedCustomer.Of("Olga", "6bc99d76-9846-45b1-8ed1-d133e64c4386", First, BuysPaysAndGetsThePackageSent);

    private static readonly NamedCustomer Pia =
        NamedCustomer.Of("Pia", "9642cfff-b884-4dad-994d-4f7bad826f22", First, BuysPaysAndGetsThePackageSent);

    private static readonly NamedCustomer Quinn =
        NamedCustomer.Of("Quinn", "9c16a4bd-9c50-46da-8269-03392c1112a4", First, BuysPaysAndGetsThePackageSent);

    private static readonly NamedCustomer Lea =
        NamedCustomer.Of("Lea", "f098c4f2-63e1-4f74-b214-bc8075a635b9", First, BuysPaysAndGetsThePackageSent);

    private static IReadOnlyList<Scenario> All(FaultTimings timings) =>
    [
        new("tools", [], []),
        new("integration", [], []),
        new("observability", [Ben], [PaymentAnswersLoseTheirTraceContext("ben-payment-answers", Ben)]),
        new("idempotency", [Chloe], [PaymentAuthorizedDeliveredTwice("chloe-authorized", Chloe)]),
        new("delivery-guarantees", [Dan, Eva, Finn],
        [
            new ScenarioFault(
                "dan-payments-external-fails-once",
                $"The transaction of {nameof(MartenEventPublisher)} fails once for Dan's authorization",
                AlwaysOn,
                new InTheStore(new SubscriptionFaults.FailOnceAfterHandling(SubscriptionFaults.EventMatch.Of(
                    nameof(MartenEventPublisher), typeof(PaymentEvent.PaymentAuthorized), IdOf(Dan))))),
            new ScenarioFault(
                "broker-unreachable",
                "The message broker is unreachable for 2 minutes",
                OffAtStart,
                new OnTheBus(new MessageFaults.FailEveryPublish(
                    MessageFaults.MessageMatch.EveryMessage(), TimeSpan.FromMinutes(2)))),
            new ScenarioFault(
                "eva-stock-check-fails",
                "The warehouse's stock check fails for Eva",
                OnAtStart,
                new AtTheWarehouse(IdOf(Eva), SandboxWarehouse.Fault.StockCheckFails)),
            TooLongTrackingNumbers("finn-too-long-tracking-numbers", OffAtStart, Finn)
        ]),
        new Scenario("concurrency-and-consistency", [], []).OfferingTheSlowView(),
        new Scenario("ordering", [Gaby, Hugo, Ivy, Igor],
            [
                StockReservedDelayed("gaby-stock-reserved-delayed", Gaby, timings),
                StockReservedDelayed("ivy-stock-reserved-delayed", Ivy, timings),
                new ScenarioFault(
                    "igor-confirm-package-sent-slow",
                    "Handling Igor's ConfirmPackageSent is slow",
                    AlwaysOn,
                    new OnTheBus(new MessageFaults.SlowHandling(
                        MessageFaults.MessageMatch.Of(typeof(ConfirmPackageSent), IdOf(Igor)),
                        timings.SlowSend)))
            ])
            .OfferingTwoConsumersPerQueue()
            .RollingBackAnAppendEveryMinute(),
        new("compensation-and-deadlines", [Jan, Jo, Kim],
        [
            FirstCaptureRefused("jan-first-capture-refused", Jan),
            FirstCaptureRefused("jo-first-capture-refused", Jo)
        ]),
        new("tests", [], []),
        new("incident-01", [Mia], [PaymentAnswersLoseTheirTraceContext("mia-payment-answers", Mia)]),
        new("incident-02", [Noah], [PaymentAuthorizedDeliveredTwice("noah-authorized", Noah)]),
        new("incident-03", [Olga], [TooLongTrackingNumbers("olga-too-long-tracking-numbers", AlwaysOn, Olga)]),
        new("incident-04", [Pia],
        [
            new ScenarioFault(
                "pia-order-status-write-slow",
                "Writing Pia's order statuses is slow",
                AlwaysOn,
                new InTheStore(SlowOrderStatuses(IdOf(Pia), timings.SlowWrite)))
        ]),
        new("incident-05", [Quinn], [FirstCaptureRefused("quinn-first-capture-refused", Quinn)]),
        new("incident-06", [Lea],
        [
            new ScenarioFault(
                "lea-capture-commit-fails-once",
                "Committing Lea's captured payment to her order status fails once",
                AlwaysOn,
                new InTheDatabase(IdOf(Lea), DatabaseFaults.Fault.CommitOfTheCapturedPaymentInTheOrderStatusFailsOnce))
        ])
    ];

    public static Scenario Named(string name) => Named(name, FaultTimings.NoFaults());

    public static Scenario Named(string name, FaultTimings timings)
    {
        var all = All(timings);

        return all.FirstOrDefault(scenario => scenario.Name == name)
               ?? throw new InvalidOperationException(
                   $"Workshop:Scenario '{name}' is not one of the allowed values: {string.Join(", ", all.Select(scenario => scenario.Name))}");
    }

    public static SubscriptionFaults.SlowWrite SlowOrderStatuses(string customerId, TimeSpan by) =>
        new(SubscriptionFaults.EventMatch.Of("order-statuses", typeof(Orders.Messaging.OrderEvent), customerId), by);

    private static ScenarioFault StockReservedDelayed(string id, NamedCustomer customer, FaultTimings timings) =>
        new(id,
            $"{customer.Name}'s StockReserved comes late",
            AlwaysOn,
            new OnTheBus(new MessageFaults.Delay(
                MessageFaults.MessageMatch.Of(typeof(StockReserved), IdOf(customer)), timings.StockReservedDelay)));

    private static ScenarioFault PaymentAnswersLoseTheirTraceContext(string id, NamedCustomer customer) =>
        new(id,
            $"{customer.Name}'s payment answers go out without traceparent",
            AlwaysOn,
            new OnTheBus(new MessageFaults.RemoveTraceContext(
                MessageFaults.MessageMatch.Of(typeof(IPaymentExternalEvent), IdOf(customer)))));

    private static ScenarioFault PaymentAuthorizedDeliveredTwice(string id, NamedCustomer customer) =>
        new(id,
            $"{customer.Name}'s PaymentAuthorized is delivered twice",
            AlwaysOn,
            new OnTheBus(new MessageFaults.DeliverTwice(
                MessageFaults.MessageMatch.Of(typeof(Payments.Messaging.PaymentAuthorized), IdOf(customer)))));

    private static ScenarioFault TooLongTrackingNumbers(string id, Switch when, NamedCustomer customer) =>
        new(id,
            $"The warehouse sends {customer.Name}'s packages with tracking numbers longer than 255 characters",
            when,
            new AtTheWarehouse(IdOf(customer), SandboxWarehouse.Fault.TooLongTrackingNumbers));

    private static ScenarioFault FirstCaptureRefused(string id, NamedCustomer customer) =>
        new(id,
            $"The payment provider refuses {customer.Name}'s first capture",
            AlwaysOn,
            new AtThePaymentProvider(IdOf(customer), SandboxPaymentGateway.Fault.RefuseTheFirstCapture));

    private static string IdOf(NamedCustomer customer) => customer.Id.ToString();
}
