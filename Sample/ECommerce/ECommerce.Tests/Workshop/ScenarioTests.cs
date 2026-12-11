using System.Diagnostics;
using Core.Marten.Subscriptions.Faults;
using Core.Messaging;
using Core.Messaging.Faults;
using ECommerce.Workshop;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Payments.Messaging;
using Payments.Sandbox;
using Shipments.Messaging;
using Shipments.Sandbox;
using Shouldly;
using Xunit;
using static ECommerce.Workshop.Scenario;

namespace ECommerce.Tests.Workshop;

[Trait("Category", "SkipCI")]
public sealed class ScenarioTests: IAsyncDisposable
{
    private static readonly FaultTimings Timings =
        new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));

    private static readonly string[] Exercises =
    [
        "tools", "integration", "observability", "idempotency", "delivery-guarantees",
        "concurrency-and-consistency", "ordering", "compensation-and-deadlines", "tests"
    ];

    private static readonly string[] Incidents =
        ["incident-01", "incident-02", "incident-03", "incident-04", "incident-05", "incident-06"];

    private static readonly ActivitySource Tracing = new(nameof(ScenarioTests));

    private readonly FakeTimeProvider clock = new();
    private readonly MessageFaults messageFaults;
    private readonly SubscriptionFaults subscriptionFaults;
    private readonly SandboxPaymentGateway paymentGateway;
    private readonly RecordingBus sentPackages = new();
    private readonly SandboxWarehouse warehouse;
    private readonly NpgsqlDataSource views;
    private readonly string orderStatuses = $"scenario_tests_order_status_{Guid.NewGuid():N}";
    private readonly DatabaseFaults databaseFaults;
    private readonly RecordingBus delivered = new();
    private readonly FaultyMessageBus bus;
    private readonly string anotherCustomer = Guid.NewGuid().ToString();
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source == Tracing,
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
    };

    public ScenarioTests()
    {
        ActivitySource.AddActivityListener(listener);
        messageFaults = new MessageFaults(clock);
        subscriptionFaults = new SubscriptionFaults(clock);
        paymentGateway = new SandboxPaymentGateway(new RecordingBus(), new FakeTimeProvider(), TimeSpan.FromMinutes(10));
        warehouse = new SandboxWarehouse(sentPackages, clock, []);
        views = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("ConnectionStrings__orders")!);
        using (var create = views.CreateCommand($"create table {orderStatuses} (id text primary key, data jsonb)"))
            create.ExecuteNonQuery();
        databaseFaults = new DatabaseFaults(views, orderStatuses);
        bus = new FaultyMessageBus(delivered, messageFaults);
    }

    public static TheoryData<string> AllScenarios() => new(Exercises.Concat(Incidents).ToArray());

    public static TheoryData<string> IncidentScenarios() => new(Incidents);

    [Theory]
    [MemberData(nameof(AllScenarios))]
    public async Task StartingScenario_TurnsOnFaultsOnlyForItsNamedCustomers(string name)
    {
        var scenario = Scenarios.Named(name, Timings);

        var running = Start(scenario);

        foreach (var fault in scenario.Faults)
        {
            running.IsOn(fault).ShouldBe(fault.When != Scenario.Switch.OffAtStart, $"{fault.Label} on");
            if (fault.When == Scenario.Switch.OffAtStart)
                continue;

            var namedCustomer = fault.CustomerId.ShouldNotBeNull();
            scenario.Customers.ShouldContain(customer => customer.Id.ToString() == namedCustomer,
                $"the named customers of {name}");
            (await Hits(fault, namedCustomer)).ShouldBeTrue($"{fault.Label}, acting as the named customer");
            (await Hits(fault, anotherCustomer)).ShouldBeFalse($"{fault.Label}, acting as another customer");
        }
    }

    [Theory]
    [MemberData(nameof(IncidentScenarios))]
    public void StartingIncident_TurnsOnFaultWithoutNamingExercise(string name)
    {
        var scenario = Scenarios.Named(name, Timings);

        var running = Start(scenario);

        scenario.Faults.ShouldNotBeEmpty();
        scenario.Faults.ShouldAllBe(fault => running.IsOn(fault));
        scenario.Customers.Count.ShouldBe(1);
        running.Switches().ShouldBeEmpty("switches the page shows");
        running.OffersTheSlowView.ShouldBeFalse();
        foreach (var exercise in Exercises[1..8])
            Describe(scenario).ShouldNotContain(exercise, Case.Insensitive);
    }

    [Fact]
    public void DeliveryGuaranteesScenario_ExposesBrokerOutageStockCheckAndTrackingNumberSwitches()
    {
        var running = Start(Scenarios.Named("delivery-guarantees", Timings));

        running.Switches().Select(live => (live.Id, live.On)).ShouldBe(
        [
            ("broker-unreachable", false),
            ("eva-stock-check-fails", true),
            ("finn-too-long-tracking-numbers", false)
        ], ignoreOrder: true);
    }

    [Fact]
    public void OrderingScenario_DelaysStockAndHoldsQueueBehindIgorsSend()
    {
        var scenario = Scenarios.Named("ordering", Timings);

        scenario.Faults.Select(fault => fault.Id).ShouldBe(
            ["gaby-stock-reserved-delayed", "ivy-stock-reserved-delayed", "igor-confirm-package-sent-slow"],
            ignoreOrder: true);
        scenario.Customers.Select(customer => customer.Name).ShouldBe(["Gaby", "Hugo", "Ivy", "Igor"]);
        scenario.Customer("Igor")!.BuysAgainEvery.ShouldBe(TimeSpan.FromMinutes(2));
        scenario.OffersTwoConsumersPerQueue.ShouldBeTrue();
        Start(scenario).Switches().ShouldBeEmpty();
    }

    [Fact]
    public void ConcurrencyAndConsistencyScenario_HasNoNamedCustomersAndOnlySlowView()
    {
        var scenario = Scenarios.Named("concurrency-and-consistency", Timings);

        scenario.Customers.ShouldBeEmpty();
        scenario.Faults.ShouldBeEmpty();
        scenario.OffersTheSlowView.ShouldBeTrue();
        scenario.OffersTwoConsumersPerQueue.ShouldBeFalse();
    }

    [Fact]
    public async Task StartingWithoutScenario_LeavesNoFaultOn()
    {
        var running = new WorkshopScenario(
            null, messageFaults, subscriptionFaults, paymentGateway, warehouse, databaseFaults);

        running.Scenario.ShouldBeNull();
        running.Switches().ShouldBeEmpty();
        (await PublishedFor(Guid.NewGuid().ToString(), ExamplePaymentAuthorized())).Count.ShouldBe(1);
    }

    [Fact]
    public void NamedCustomers_HaveSameIdsInEveryRun()
    {
        Scenarios.Named("observability").Customer("Ben")!.Id
            .ShouldBe(Guid.Parse("de5ea32a-c6a2-45b7-8ad2-c8dec11c76d1"));
        Scenarios.Named("observability").Customer("Chloe").ShouldBeNull();
    }

    [Fact]
    public void UnknownScenario_StopsStartAndNamesAllowedScenarios() =>
        Should.Throw<InvalidOperationException>(() => Scenarios.Named("observabilty"))
            .Message.ShouldContain("observability");

    public async ValueTask DisposeAsync()
    {
        bus.Dispose();
        await using (var drop = views.CreateCommand($"drop table {orderStatuses}"))
            await drop.ExecuteNonQueryAsync();
        await views.DisposeAsync();
        listener.Dispose();
    }

    private WorkshopScenario Start(Scenario scenario) =>
        new(scenario, messageFaults, subscriptionFaults, paymentGateway, warehouse, databaseFaults);

    private async Task<bool> Hits(ScenarioFault fault, string customerId) =>
        fault.Edge switch
        {
            OnTheBus onTheBus => await HitsOnTheBus(onTheBus, customerId),
            InTheStore inTheStore =>
                inTheStore.Fault.Match.CustomerId == customerId && subscriptionFaults.IsOn(inTheStore.Fault),
            AtThePaymentProvider => await FailsFor(customerId,
                () => paymentGateway.Capture(PaymentIdOf(), 10, CancellationToken.None)),
            InTheDatabase => CommittingTheCapturedPaymentFailsFor(customerId),
            AtTheWarehouse { Fault: SandboxWarehouse.Fault.TooLongTrackingNumbers } =>
                await SendsATooLongTrackingNumberFor(customerId),
            AtTheWarehouse => await FailsFor(customerId, () =>
            {
                warehouse.IsInStock(ShipmentIdOf(), new ProductItem(Guid.NewGuid(), 1));
                return Task.CompletedTask;
            }),
            _ => throw new ArgumentOutOfRangeException(nameof(fault), fault, "Unknown edge")
        };

    private async Task<bool> HitsOnTheBus(OnTheBus onTheBus, string customerId)
    {
        object message = onTheBus.Fault.Match.Type == typeof(StockReserved)
            ? new StockReserved(ShipmentIdOf().Value, "order", DateTimeOffset.UtcNow)
            : onTheBus.Fault.Match.Type == typeof(ConfirmPackageSent)
                ? new ConfirmPackageSent(ShipmentIdOf().Value, "carrier", "tracking", null)
                : onTheBus.Fault.Match.Type == typeof(Orders.Messaging.PaymentAuthorized)
                    ? new Orders.Messaging.PaymentAuthorized("order", "payment", DateTimeOffset.UtcNow)
                    : ExamplePaymentAuthorized();
        if (onTheBus.Fault is MessageFaults.SlowHandling slow)
            return messageFaults.IsOn(slow) && slow.Match.Matches(message, customerId);

        IReadOnlyList<(object Message, Activity? Trace)> published;
        using (Tracing.StartActivity("publisher"))
            published = await PublishedFor(customerId, message);

        return onTheBus.Fault switch
        {
            MessageFaults.RemoveTraceContext => published[0].Trace == null,
            MessageFaults.DeliverTwice => published.Count == 2,
            MessageFaults.Delay => published.Count == 0,
            _ => false
        };
    }

    private async Task<IReadOnlyList<(object Message, Activity? Trace)>> PublishedFor(string customerId,
        object message)
    {
        delivered.Clear();

        using (MessageContext.ForCustomer(customerId))
            await bus.Publish([message], CancellationToken.None);

        return delivered.Published;
    }

    private async Task<bool> SendsATooLongTrackingNumberFor(string customerId)
    {
        var shipmentId = ShipmentIdOf();
        using (MessageContext.ForCustomer(customerId))
            await warehouse.Request(shipmentId, [new ProductItem(Guid.NewGuid(), 1)], CancellationToken.None);
        await warehouse.Send(shipmentId, CancellationToken.None);

        return sentPackages.Published.Select(sent => sent.Message).OfType<ConfirmPackageSent>()
            .Any(sent => sent.ShipmentId == shipmentId.Value && sent.TrackingNumber.Length > 255);
    }

    private bool CommittingTheCapturedPaymentFailsFor(string customerId)
    {
        var id = Guid.NewGuid().ToString();
        using (var insert = views.CreateCommand(
                   $$"""insert into {{orderStatuses}} values ('{{id}}', '{"CustomerId": "{{customerId}}", "Payment": "Authorized"}')"""))
            insert.ExecuteNonQuery();
        try
        {
            using var update = views.CreateCommand(
                $$"""update {{orderStatuses}} set data = data || '{"Payment": "Captured"}' where id = '{{id}}'""");
            update.ExecuteNonQuery();
            return false;
        }
        catch (PostgresException failed)
        {
            return failed.MessageText.Contains("could not serialize access");
        }
    }

    private static async Task<bool> FailsFor(string customerId, Func<Task> call)
    {
        using var _ = MessageContext.ForCustomer(customerId);
        try
        {
            await call();
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static Payments.Messaging.PaymentAuthorized ExamplePaymentAuthorized() =>
        new("order", PaymentIdOf().Value, DateTimeOffset.UtcNow);

    private static PaymentId PaymentIdOf() => new($"urn:ecommerce:payment:{Guid.NewGuid()}");

    private static ShipmentId ShipmentIdOf() => new($"urn:ecommerce:shipment:{Guid.NewGuid()}");

    private static string Describe(Scenario scenario) =>
        $"{scenario.Name} {string.Join(",", scenario.Faults.Select(fault => fault.Label))} "
        + $"{string.Join(",", scenario.Faults.Select(fault => fault.Id))} "
        + string.Join(",", scenario.Customers);

    private sealed class RecordingBus: IMessageBus
    {
        private readonly List<(object Message, Activity? Trace)> published = [];

        public IReadOnlyList<(object Message, Activity? Trace)> Published
        {
            get
            {
                lock (published)
                    return published.ToList();
            }
        }

        public void Clear()
        {
            lock (published)
                published.Clear();
        }

        public Task Publish(IReadOnlyList<object> messages, CancellationToken ct)
        {
            lock (published)
                published.AddRange(messages.Select(message =>
                    (message, MessageContext.SendsTraceContext ? Activity.Current : null)));
            return Task.CompletedTask;
        }
    }
}
