using System.Text.RegularExpressions;
using ECommerce.WorkshopKit.Tests;
using ModelContextProtocol.Client;
using Ogooreck.API;
using Ogooreck.Kafka;
using Shouldly;
using Xunit;
using static ECommerce.Tests.Purchase.OrderRequests;
using static ECommerce.WorkshopKit.Tests.AgentConfigs;
using static Ogooreck.API.ApiSpecification;
using CartMessages = Carts.Messaging;
using OrderMessages = Orders.Messaging;
using OrderRequests = ECommerce.Tests.Purchase.OrderRequests;

namespace ECommerce.Tests.Workshop;

public sealed class McpWorkshop: IAsyncLifetime
{
    private const string Database = "Database=postgres;Username=postgres;Password=postgres";

    public WorkshopPorts Ports { get; } = WorkshopPorts.Free();

    private DockerCompose compose = null!;

    public ShopApps Shop { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        compose = new DockerCompose($"workshop-mcp-tests-{Guid.NewGuid():N}", Ports.Environment());
        await compose.Up(["--profile", "workshop-services"],
            "postgres", "kafka", "rabbitmq", "otel-lgtm", "kafbat-ui", "grafana-mcp", "postgres-agent-role",
            "postgres-mcp", "postgres-mcp-bridge", "kafbat-mcp-bridge", "rabbitmq-mcp");

        var postgres = $"Host=localhost;Port={Ports.Postgres};{Database}";
        Shop = new ShopApps("kafka", shop => KafkaPlugin.Decorating<string, byte[]>().Read(shop.Observe),
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:carts"] = postgres,
                ["ConnectionStrings:orders"] = postgres,
                ["ConnectionStrings:payments"] = postgres,
                ["ConnectionStrings:shipments"] = postgres,
                ["EventStore:ConnectionString"] = postgres,
                ["ConnectionStrings:kafka"] = $"localhost:{Ports.Kafka}",
                ["ConnectionStrings:rabbitmq"] = $"amqp://guest:guest@localhost:{Ports.RabbitMQ}",
                ["Grafana:OtlpEndpoint"] = $"http://localhost:{Ports.OtlpHttp}"
            });
        await Shop.Start(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await Shop.DisposeAsync();
        await compose.Down("--profile", "workshop-services");
    }

    public async Task<McpClient> Connected(Agent agent, string server, CancellationToken ct)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        McpClient client;
        while (true)
        {
            try
            {
                client = await Connect(ServersOf(agent)[server], Ports, ct);
                break;
            }
            catch (Exception) when (!deadline.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            }
        }

        if (server == "rabbitmq")
            await Call(client, "rabbitmq_broker_initialize_connection", new()
            {
                ["broker_hostname"] = "rabbitmq",
                ["port"] = 5672,
                ["use_tls"] = false,
                ["username"] = "guest",
                ["password"] = "guest"
            }, ct);

        return client;
    }
}

[CollectionDefinition(Name)]
public sealed class McpWorkshopCollection: ICollectionFixture<McpWorkshop>
{
    public const string Name = "McpWorkshop";
}

public static class McpScenarioTests
{
    [Trait("Category", "SkipCI")]
    [Collection(McpWorkshopCollection.Name)]
    public abstract class OnTheWorkshopServices(ECommerceApps apps, McpWorkshop workshop, string? scenario)
        : ScenarioSpecification(apps)
    {
        protected override ShopApps Shop => workshop.Shop;

        protected TestStep WorkshopRuns => TheWorkshopRuns(scenario!);

        protected static Purchase NamedPurchase(string scenario, string name) =>
            new(Customer(scenario, name).Id);

        protected async Task<string> Using(string server, string tool, Dictionary<string, object?> arguments)
        {
            await using var client = await workshop.Connected(Agent.ClaudeCode, server, Ct);
            return await Call(client, tool, arguments, Ct);
        }

        protected Task<string> Sql(string query) =>
            Using("postgres", "execute_sql", new() { ["sql"] = query });

        protected Task<string> Traces(string traceQl) =>
            Using("grafana", "search_tempo_traces", new() { ["datasourceUid"] = "tempo", ["query"] = traceQl });

        protected Task<string> Logs(string logQl) =>
            Using("grafana", "query_loki_logs",
                new() { ["datasourceUid"] = "loki", ["logql"] = logQl, ["startRfc3339"] = "now-1h" });

        protected Task<string> Prometheus(string query) =>
            Using("grafana", "query_prometheus",
                new()
                {
                    ["datasourceUid"] = "prometheus",
                    ["expr"] = query,
                    ["queryType"] = "instant",
                    ["endTime"] = "now"
                });

        protected Task<string> AlertRules() =>
            Using("grafana", "alerting_rules_read", new() { ["operation"] = "list" });

        protected Task<string> Topic(string topic, string filter) =>
            Using("kafbat", "getTopicMessagesV2",
                new()
                {
                    ["clusterName"] = "e-commerce",
                    ["topicName"] = topic,
                    ["mode"] = "EARLIEST",
                    ["stringFilter"] = filter,
                    ["limit"] = 100
                });

        protected async Task Eventually(Func<Task> check)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            while (true)
            {
                try
                {
                    await check();
                    return;
                }
                catch (Exception) when (!deadline.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
                }
            }
        }

        protected Task TracesFound(string traceQl) =>
            Eventually(async () => (await Traces(traceQl)).ShouldContain("traceID"));

        protected Task LogsShow(string logQl, string text) =>
            Eventually(async () => (await Logs(logQl)).ShouldContain(text));

        protected string EventsTable =>
            "(" + string.Join(" union all ", Schemas.Select(schema =>
                $"select stream_id, version, seq_id, type, data, correlation_id, headers, timestamp from {schema}.mt_events")) +
            ") as events";

        protected Task<string> EventsOf(string streamId) =>
            Sql($"select version, type, data from {EventsTable} where stream_id = '{streamId}' order by version");

        protected static ISet<string> TraceIdsIn(string searchResult) =>
            Regex.Matches(searchResult, "\"traceID\"\\s*:\\s*\"([0-9a-f]+)\"")
                .Select(match => match.Groups[1].Value).ToHashSet();

        protected static IReadOnlyDictionary<string, int> MessageIdsIn(string records) =>
            Regex.Matches(records, "messageId\\\\?\"\\s*:\\s*\\\\?\"([0-9a-f-]{36})")
                .GroupBy(match => match.Groups[1].Value)
                .ToDictionary(ids => ids.Key, ids => ids.Count());

        protected static long NumberOf(string rows, string column)
        {
            var value = Regex.Match(rows, $"'{column}': (\\d+)");
            value.Success.ShouldBeTrue($"{column} in {rows}");
            return long.Parse(value.Groups[1].Value);
        }
    }

    public class FindingAPurchase(ECommerceApps apps, McpWorkshop workshop)
        : OnTheWorkshopServices(apps, workshop, null)
    {
        [Fact]
        public async Task TheAgentFindsAPurchaseThroughTheShippedServers()
        {
            var purchase = AnotherCustomersPurchase();

            await Shipments.Given(Paid(purchase))
                .When(SendPackage(purchase))
                .Then([], Ct);

            await TracesFound($"{{ span.eventdriven.stream.name = \"{purchase.OrderStream}\" }}");
            var streams = string.Join(", ", purchase.Streams.Select(stream => $"'{stream}'"));
            var events = await Sql(
                $"select stream_id, version, type, data, headers from {EventsTable} where stream_id in ({streams}) order by timestamp");
            foreach (var stream in purchase.Streams)
                events.ShouldContain(stream);
            (await Sql($"select data from {SchemaOf(Orders.Services)}.mt_doc_orderstatusdocument where id = '{purchase.OrderStream}'"))
                .ShouldContain("Completed");
            (await Sql($"select name, last_seq_id from {SchemaOf(Orders.Services)}.mt_event_progression"))
                .ShouldContain("order-statuses");
            (await Sql($"select name, last_seq_id from {SchemaOf(Payments.Services)}.mt_event_progression"))
                .ShouldContain("MartenEventPublisher");
            foreach (var channel in (string[])
                     ["orders-internal", "payments-requests", "payments-responses", "shipments-requests", "shipments-responses"])
                (await Topic(channel, purchase.OrderId.Tail)).ShouldContain(purchase.OrderId.Tail, Case.Sensitive, $"messages on {channel}");
        }
    }

    public class InObservability(ECommerceApps apps, McpWorkshop workshop)
        : OnTheWorkshopServices(apps, workshop, "observability")
    {
        [Fact]
        public async Task TheAgentFindsTheIdsOfAPurchaseAndWhereBensTraceBreaks()
        {
            var bensPurchase = NamedPurchase("observability", "Ben");
            var anotherPurchase = AnotherCustomersPurchase();

            await Payments.Given([WorkshopRuns, .. Paid(anotherPurchase), .. WaitingForThePayment(bensPurchase)])
                .When(PayOnTheCheckoutPage(bensPurchase.PaymentId))
                .Then([], Ct);

            var streams = string.Join(", ", anotherPurchase.Streams.Select(stream => $"'{stream}'"));
            var ids = await Sql($"""
                                 select count(distinct correlation_id) as correlation_ids from {EventsTable}
                                 where stream_id in ({streams}) and type <> 'product_item_added_to_shopping_cart'
                                 """);
            NumberOf(ids, "correlation_ids").ShouldBe(2, ids);

            var authorized = await Sql($"""
                                        select correlation_id from {EventsTable}
                                        where stream_id = '{bensPurchase.PaymentStream}' and type = 'payment_authorized'
                                        """);
            var correlationId = Regex.Match(authorized, "'correlation_id': '([^']+)'").Groups[1].Value;
            await Eventually(async () =>
                TraceIdsIn(await Traces($"{{ span.messaging.message.correlation_id = \"{correlationId}\" }}"))
                    .Count.ShouldBeGreaterThan(1, "traces of Ben's payment"));

            var bensAnswers = await Topic("payments-responses", bensPurchase.PaymentId.Tail);
            var otherAnswers = await Topic("payments-responses", anotherPurchase.PaymentId.Tail);
            bensAnswers.ShouldContain("messageId");
            bensAnswers.ShouldContain("customerId");
            bensAnswers.ShouldNotContain("traceparent");
            otherAnswers.ShouldContain("traceparent");
        }
    }

    public class InIdempotency(ECommerceApps apps, McpWorkshop workshop)
        : OnTheWorkshopServices(apps, workshop, "idempotency")
    {
        [Fact]
        public async Task TheAgentProvesThatARepeatedCommandChangedNothing()
        {
            var purchase = AnotherCustomersPurchase();
            var lastVersion =
                $"select max(version) as last_version from {EventsTable} where stream_id = '{purchase.OrderStream}'";

            await Payments.Given([WorkshopRuns, .. WaitingForThePayment(purchase)])
                .When(PayOnTheCheckoutPage(purchase.PaymentId))
                .Then([], Ct);
            var recorded = PublishedFor<OrderMessages.RecordOrderPaymentAuthorization>(purchase);
            var before = NumberOf(await Sql(lastVersion), "last_version");

            await Orders.Given()
                .When(Publish(recorded))
                .Then([], Ct);

            NumberOf(await Sql(lastVersion), "last_version").ShouldBe(before);
            await TracesFound(
                $"{{ span.eventdriven.command.type = \"RecordOrderPaymentAuthorization\" && span.eventdriven.stream.name = \"{purchase.OrderStream}\" }}");
        }

        [Fact]
        public async Task TheAgentProvesThatALateFailureOfAnOldPaymentChangedNothing()
        {
            var purchase = AnotherCustomersPurchase();
            var lastVersion =
                $"select max(version) as last_version from {EventsTable} where stream_id = '{purchase.OrderStream}'";

            await Payments.Given([
                    WorkshopRuns, .. CheckedOut(purchase), Time.Passes(TimeSpan.FromHours(24)),
                    On(Orders, RetryOrderPayment(purchase.CustomerId, purchase.OrderId)),
                    On(Orders, OrderRequests.PayNow(purchase.CustomerId, purchase.OrderId, purchase.RetriedPaymentId))
                ])
                .When(PayOnTheCheckoutPage(purchase.RetriedPaymentId))
                .Then([], Ct);
            var before = NumberOf(await Sql(lastVersion), "last_version");

            await Orders.Given()
                .When(Publish(new OrderMessages.PaymentFailed(purchase.OrderId.Value, purchase.PaymentId.Value, Time.Now)))
                .Then([], Ct);

            NumberOf(await Sql(lastVersion), "last_version").ShouldBe(before);
        }

        [Fact]
        public async Task TheAgentProvesThatARepeatedCheckoutPlacedOneOrder()
        {
            var purchase = AnotherCustomersPurchase();
            var orders =
                $"select count(distinct stream_id) as orders from {EventsTable} where stream_id = '{purchase.OrderStream}'";

            await Carts.Given([WorkshopRuns, .. Cart(purchase)])
                .When(CheckOut(purchase))
                .Then([], Ct);
            var checkedOut = PublishedFor<CartMessages.ShoppingCartCheckedOut>(purchase);

            await Carts.Given()
                .When(Publish(checkedOut))
                .Then([], Ct);

            NumberOf(await Sql(orders), "orders").ShouldBe(1);
            NumberOf(await Sql(
                    $"select count(*) as placed from {EventsTable} where stream_id = '{purchase.OrderStream}' and type = 'order_placed'"),
                "placed").ShouldBe(1);
        }

        [Fact]
        public async Task TheAgentProvesThatChloeWasChargedOnce()
        {
            var chloesPurchase = NamedPurchase("idempotency", "Chloe");

            await Shipments.Given([WorkshopRuns, .. Paid(chloesPurchase)])
                .When(SendPackage(chloesPurchase))
                .Then([], Ct);

            var charges = await Sql($"""
                                     select stream_id, count(*) from {EventsTable}
                                     where type = 'payment_captured'
                                     group by stream_id having count(*) > 1
                                     """);
            charges.ShouldNotStartWith("Error");
            charges.ShouldNotContain("urn:ecommerce:payment:");
            MessageIdsIn(await Topic("payments-responses", chloesPurchase.PaymentId.Tail)).Values
                .ShouldContain(2, "message ids of Chloe's payment answers");
            await TracesFound(
                $"{{ span.eventdriven.command.type = \"RecordOrderPaymentAuthorization\" && span.eventdriven.stream.name = \"{chloesPurchase.OrderStream}\" }}");
        }
    }

    public class InDeliveryGuarantees(ECommerceApps apps, McpWorkshop workshop)
        : OnTheWorkshopServices(apps, workshop, "delivery-guarantees")
    {
        [Fact]
        public async Task TheAgentFindsWhyDansAuthorizationCameTwice()
        {
            var dansPurchase = NamedPurchase("delivery-guarantees", "Dan");

            await Payments.Given([WorkshopRuns, .. WaitingForThePayment(dansPurchase)])
                .When(PayOnTheCheckoutPage(dansPurchase.PaymentId))
                .Then([], Ct);

            await LogsShow("{service_name=\"payments\"} |= \"MartenEventPublisher\"",
                "Subscription 'MartenEventPublisher' failed");
            (await Sql($"select name, last_seq_id from {SchemaOf(Payments.Services)}.mt_event_progression where name like 'MartenEventPublisher%'"))
                .ShouldContain("MartenEventPublisher");
            MessageIdsIn(await Topic("payments-responses", dansPurchase.PaymentId.Tail)).Values
                .ShouldContain(2, "message ids of Dan's payment answers");
        }

        [Fact]
        public async Task TheAgentReadsEvasDeadLetterWithItsReason()
        {
            var evasPurchase = NamedPurchase("delivery-guarantees", "Eva");

            await Carts.Given([WorkshopRuns, .. Cart(evasPurchase)])
                .When(CheckOut(evasPurchase))
                .Then([], Ct);

            (await Topic("shipments-requests-dlt", evasPurchase.OrderId.Tail))
                .ShouldContain("kafka_dlt-exception-message");
        }

        [Fact]
        public async Task TheAgentReadsTheDeadLetterOfTheOrderStatusesWithItsReason()
        {
            var finnsPurchase = NamedPurchase("delivery-guarantees", "Finn");

            await Shipments.Given([WorkshopRuns, SwitchFault("finn-too-long-tracking-numbers", true), .. Paid(finnsPurchase)])
                .When(SendPackage(finnsPurchase))
                .Then([], Ct);

            await Eventually(async () =>
            {
                var deadLetters = await Sql($"select data from {SchemaOf(Orders.Services)}.mt_doc_deadletterevent");
                deadLetters.ShouldContain(finnsPurchase.OrderStream);
                deadLetters.ShouldContain("order-statuses");
                deadLetters.ShouldContain("value too long for type character varying(255)");
            });
            await LogsShow("{service_name=\"orders\"} |= \"order-statuses\"",
                "Subscription 'order-statuses' dead-lettered the event");

            await Carts.Given()
                .When(WorkshopRequests.SwitchFault("finn-too-long-tracking-numbers", false))
                .Then([], Ct);
        }

        [Fact]
        public async Task TheAgentSeesTheForwardersWaitWhileTheBrokerIsUnreachable()
        {
            var purchase = AnotherCustomersPurchase();
            var anotherPurchase = AnotherCustomersPurchase();
            var carts = SchemaOf(Carts.Services);
            var checkpointAndHead = $"""
                                     select last_seq_id as checkpoint, (select max(seq_id) from {carts}.mt_events) as head
                                     from {carts}.mt_event_progression where name = 'shopping-carts-external:All'
                                     """;

            await Carts.Given([WorkshopRuns, SwitchFault("broker-unreachable", true), .. Cart(purchase)])
                .When(CheckOut(purchase))
                .Then([ExpectConsumerFailure()], Ct);
            var during = await Sql(checkpointAndHead);
            var checkpointDuring = NumberOf(during, "checkpoint");
            var headDuring = NumberOf(during, "head");
            checkpointDuring.ShouldBeLessThan(headDuring, $"the forwarder's checkpoint during the outage: {during}");

            await Carts.Given(Cart(anotherPurchase))
                .When(CheckOut(anotherPurchase))
                .Then([ExpectConsumerFailure()], Ct);
            var later = await Sql(checkpointAndHead);
            NumberOf(later, "checkpoint").ShouldBe(checkpointDuring, later);
            NumberOf(later, "head").ShouldBeGreaterThan(headDuring, later);
            await Eventually(async () =>
                (await Prometheus(
                    "max by (eventdriven_subscription_name) (eventdriven_subscription_lag_max_milliseconds)"))
                .ShouldContain("shopping-carts-external"));
            await LogsShow("{service_name=\"carts\"} |= \"shopping-carts-external\"",
                "Subscription 'shopping-carts-external' failed");

            await Carts.Given()
                .When(WorkshopRequests.SwitchFault("broker-unreachable", false))
                .Then([], Ct);

            NumberOf(await Sql(checkpointAndHead), "checkpoint")
                .ShouldBeGreaterThan(checkpointDuring, "the forwarder's checkpoint after the outage");
            NumberOf(await Sql($"select count(*) as placed from {EventsTable} where stream_id = '{purchase.OrderStream}'"),
                "placed").ShouldBeGreaterThan(0);
            var queue = await Using("kafbat", "getConsumerGroupsPage",
                new() { ["clusterName"] = "e-commerce", ["search"] = "orders-shopping_carts-external" });
            queue.ShouldContain("orders-shopping_carts-external");
            queue.ShouldContain("consumerLag");
        }
    }

    public class InOrdering(ECommerceApps apps, McpWorkshop workshop)
        : OnTheWorkshopServices(apps, workshop, "ordering")
    {
        [Fact]
        public async Task TheAgentFindsInWhichOrderGabysAnswersCameAndWhyHerOrderWasConfirmed()
        {
            var gabysPurchase = NamedPurchase("ordering", "Gaby");

            await Orders.Given([
                    WorkshopRuns, .. CheckedOut(gabysPurchase), On(Orders, PayNow(gabysPurchase)),
                    TheMessageIsDelayed(), On(Payments, PayOnTheCheckoutPage(gabysPurchase.PaymentId)),
                    Time.Passes(Timings.StockReservedDelay)
                ])
                .When(TheDelayedMessagesAreSent())
                .Then([], Ct);

            var order = await EventsOf(gabysPurchase.OrderStream);
            order.IndexOf("order_payment_authorized", StringComparison.Ordinal).ShouldBeGreaterThan(0, order);
            order.IndexOf("order_payment_authorized", StringComparison.Ordinal)
                .ShouldBeLessThan(order.IndexOf("order_stock_reserved", StringComparison.Ordinal), order);
            order.IndexOf("order_stock_reserved", StringComparison.Ordinal)
                .ShouldBeLessThan(order.IndexOf("order_confirmed", StringComparison.Ordinal), order);
            foreach (var handled in (string[])["PaymentAuthorized", "StockReserved"])
                await TracesFound($"{{ name = \"handle {handled}\" && span.customerId = \"{gabysPurchase.CustomerId}\" }}");
        }

        [Fact]
        public async Task TheAgentFindsThatHugosHoldWasReleasedAndTheMoneyLostRuleIsNotFiring()
        {
            var hugosPurchase = NamedPurchase("ordering", "Hugo");

            await Payments.Given([
                    WorkshopRuns, .. WaitingForThePayment(hugosPurchase),
                    On(Orders, CancelOrder(hugosPurchase.CustomerId, hugosPurchase.OrderId))
                ])
                .When(PayOnTheCheckoutPage(hugosPurchase.PaymentId))
                .Then([], Ct);

            (await EventsOf(hugosPurchase.PaymentStream)).ShouldContain("payment_canceled");
            (await AlertRules()).ShouldContain("Money lost");
        }

        [Fact]
        public async Task TheAgentFindsThatIvysProductsAreNoLongerHeld()
        {
            var ivysPurchase = NamedPurchase("ordering", "Ivy");

            await Orders.Given([
                    WorkshopRuns, .. CheckedOut(ivysPurchase),
                    On(Orders, CancelOrder(ivysPurchase.CustomerId, ivysPurchase.OrderId)), TheMessageIsDelayed(),
                    Time.Passes(Timings.StockReservedDelay)
                ])
                .When(TheDelayedMessagesAreSent())
                .Then([], Ct);

            var shipment = await EventsOf(ivysPurchase.ShipmentStream);
            shipment.ShouldContain("stock_reserved");
            shipment.ShouldContain("stock_released");
            await TracesFound($"{{ name = \"handle ReleaseStock\" && span.customerId = \"{ivysPurchase.CustomerId}\" }}");
        }

        [Fact]
        public async Task TheAgentComparesTheCartsStreamWithTheRecordTheOrdersModuleReceivedAndReadsTheStreamPositions()
        {
            var purchase = AnotherCustomersPurchase();

            await Carts.Given([WorkshopRuns, .. Cart(purchase)])
                .When(CheckOut(purchase))
                .Then([], Ct);

            var cart = await EventsOf(purchase.CartStream);
            cart.ShouldContain("product_item_added_to_shopping_cart");
            cart.ShouldContain("shopping_cart_checked_out");
            MessageIdsIn(await Topic("shopping_carts-external", purchase.CartId.Value)).Count
                .ShouldBe(1, "records of the cart's summary event");
            NumberOf(await Sql(
                    $"select max(version) - min(version) + 1 - count(*) as missing from {EventsTable} where stream_id = '{purchase.CartStream}'"),
                "missing").ShouldBe(0);
        }

        [Fact]
        public async Task TheAgentFindsWhyIgorsPackageIsDeliveredAfterTheSlowSend()
        {
            var igorsPurchase = NamedPurchase("ordering", "Igor");

            await Shipments.Given([
                    WorkshopRuns, .. Paid(igorsPurchase), SendPackage(igorsPurchase), DeliverPackage(igorsPurchase),
                    TheHandlerIsHeld()
                ])
                .When(Time.Passes(Timings.SlowSend))
                .Then([], Ct);

            var shipment = await EventsOf(igorsPurchase.ShipmentStream);
            shipment.IndexOf("package_was_sent", StringComparison.Ordinal).ShouldBeGreaterThan(0, shipment);
            shipment.IndexOf("package_was_sent", StringComparison.Ordinal)
                .ShouldBeLessThan(shipment.IndexOf("package_was_delivered", StringComparison.Ordinal), shipment);
            foreach (var handled in (string[])["ConfirmPackageSent", "DeliverPackage"])
                await TracesFound($"{{ name = \"handle {handled}\" && span.customerId = \"{igorsPurchase.CustomerId}\" }}");
        }

        private TestStep TheMessageIsDelayed() =>
            Action(context => FaultyBusOf(Shipments.Services).WhenDelayedMessages(1, context.CancellationToken));

        private TestStep TheDelayedMessagesAreSent() =>
            Action(context => FaultyBusOf(Shipments.Services).WhenDelayedMessagesSent(context.CancellationToken));

        private TestStep TheHandlerIsHeld() =>
            Action(context => FaultyBusOf(Shipments.Services).WhenHeldHandlers(1, context.CancellationToken));
    }

    public class InCompensationAndDeadlines(ECommerceApps apps, McpWorkshop workshop)
        : OnTheWorkshopServices(apps, workshop, "compensation-and-deadlines")
    {
        [Fact]
        public async Task TheAgentFindsWhyARejectedOrderWasCanceledAndWhatWasReleased()
        {
            var purchase = AnotherCustomersPurchase();

            await Shipments.Given([WorkshopRuns, .. Paid(purchase)])
                .When(RejectPackage(purchase))
                .Then([], Ct);

            var order = await EventsOf(purchase.OrderStream);
            foreach (var text in (string[])["order_shipment_failed", "order_canceled", "paymentStatus", "shipmentStatus"])
                order.ShouldContain(text);
            foreach (var command in (string[])["CancelPayment", "ReleaseStock"])
                await TracesFound($"{{ span.eventdriven.command.type = \"{command}\" }}");
        }

        [Fact]
        public async Task TheAgentFindsWhyJansOrderIsNotCompleted()
        {
            var jansPurchase = NamedPurchase("compensation-and-deadlines", "Jan");

            await Shipments.Given([WorkshopRuns, .. Paid(jansPurchase)])
                .When(SendPackage(jansPurchase))
                .Then([], Ct);

            (await EventsOf(jansPurchase.PaymentStream)).ShouldContain("payment_capture_failed");
            var order = await EventsOf(jansPurchase.OrderStream);
            order.ShouldContain("order_payment_failed");
            order.ShouldContain("dueAt");
            (await AlertRules()).ShouldContain("Capture failed");
        }

        [Fact]
        public async Task TheAgentFindsWhyKimsOrderWasCanceled()
        {
            var kimsPurchase = NamedPurchase("compensation-and-deadlines", "Kim");

            await Payments.Given([WorkshopRuns, .. Paid(kimsPurchase)])
                .When(Time.Passes(TimeSpan.FromDays(7)))
                .Then([], Ct);

            (await EventsOf(kimsPurchase.PaymentStream)).ShouldContain("captureBefore");
            var order = await EventsOf(kimsPurchase.OrderStream);
            order.ShouldContain("order_canceled");
            order.ShouldContain("reason");
            await TracesFound("{ name = \"handle ExpirePaymentAuthorization\" }");
        }
    }

    public abstract class OnAnIncident(ECommerceApps apps, McpWorkshop workshop, string incident)
        : OnTheWorkshopServices(apps, workshop, incident)
    {
        protected Purchase CustomersPurchase { get; } =
            new(ECommerce.Workshop.Scenarios.Named(incident).Customers[0].Id);
    }

    public class InIncident01(ECommerceApps apps, McpWorkshop workshop): OnAnIncident(apps, workshop, "incident-01")
    {
        [Fact]
        public async Task EachEvidenceOfMiasBrokenTraceIsReachable()
        {
            var mias = CustomersPurchase;

            await Payments.Given([WorkshopRuns, .. WaitingForThePayment(mias)])
                .When(PayOnTheCheckoutPage(mias.PaymentId))
                .Then([], Ct);

            await Eventually(async () =>
                TraceIdsIn(await Traces($"{{ span.customerId = \"{mias.CustomerId}\" }}")).Count.ShouldBeGreaterThan(2));
            var answers = await Topic("payments-responses", mias.PaymentId.Tail);
            answers.ShouldContain("messageId");
            answers.ShouldContain("customerId");
            answers.ShouldNotContain("traceparent");
            (await EventsOf(mias.PaymentStream)).ShouldContain("payment_authorized");
        }
    }

    public class InIncident02(ECommerceApps apps, McpWorkshop workshop): OnAnIncident(apps, workshop, "incident-02")
    {
        [Fact]
        public async Task EachEvidenceOfNoahsTwoDeliveriesIsReachable()
        {
            var noahs = CustomersPurchase;

            await Shipments.Given([WorkshopRuns, .. Paid(noahs)])
                .When(SendPackage(noahs))
                .Then([], Ct);

            await TracesFound($"{{ name = \"handle PaymentAuthorized\" && span.customerId = \"{noahs.CustomerId}\" }}");
            MessageIdsIn(await Topic("payments-responses", noahs.PaymentId.Tail)).Values.ShouldContain(2);
            NumberOf(await Sql(
                    $"select count(*) as charges from {EventsTable} where stream_id = '{noahs.PaymentStream}' and type = 'payment_captured'"),
                "charges").ShouldBe(1);
        }
    }

    public class InIncident03(ECommerceApps apps, McpWorkshop workshop): OnAnIncident(apps, workshop, "incident-03")
    {
        [Fact]
        public async Task EachEvidenceOfOlgasDeadLetteredPackageIsReachable()
        {
            var olgas = CustomersPurchase;

            await Shipments.Given([WorkshopRuns, .. Paid(olgas)])
                .When(SendPackage(olgas))
                .Then([], Ct);

            await Eventually(async () =>
            {
                var deadLetters = await Sql($"select data from {SchemaOf(Orders.Services)}.mt_doc_deadletterevent");
                deadLetters.ShouldContain(olgas.OrderStream);
                deadLetters.ShouldContain("value too long for type character varying(255)");
            });
            await Eventually(async () =>
                (await Prometheus("sum by (messaging_destination_name) (messaging_dead_lettered_total)"))
                .ShouldContain("order-statuses"));
            await LogsShow("{service_name=\"orders\"} |= \"order-statuses\"",
                "Subscription 'order-statuses' dead-lettered the event");
        }
    }

    public class InIncident04(ECommerceApps apps, McpWorkshop workshop): OnAnIncident(apps, workshop, "incident-04")
    {
        [Fact]
        public async Task EachEvidenceOfPiasSlowViewIsReachable()
        {
            var pias = CustomersPurchase;

            await OrdersNotWaitingForTheirStatuses.Given([WorkshopRuns, .. CheckedOut(pias)])
                .When(Attempt(GetOrderStatus(pias.CustomerId, pias.OrderId)))
                .Then([], Ct);

            (await EventsOf(pias.OrderStream)).ShouldContain("order_placed");
            await Eventually(async () =>
                (await Prometheus(
                    "max by (eventdriven_subscription_name) (eventdriven_subscription_lag_max_milliseconds)"))
                .ShouldContain("order-statuses"));
        }
    }

    public class InIncident05(ECommerceApps apps, McpWorkshop workshop): OnAnIncident(apps, workshop, "incident-05")
    {
        [Fact]
        public async Task EachEvidenceOfQuinnsRefusedCaptureIsReachable()
        {
            var quinns = CustomersPurchase;

            await Shipments.Given([WorkshopRuns, .. Paid(quinns)])
                .When(SendPackage(quinns))
                .Then([], Ct);

            (await EventsOf(quinns.PaymentStream)).ShouldContain("payment_capture_failed");
            var order = await EventsOf(quinns.OrderStream);
            order.ShouldContain("order_payment_failed");
            order.ShouldContain("dueAt");
            (await AlertRules()).ShouldContain("Capture failed");
        }
    }

    public class InIncident06(ECommerceApps apps, McpWorkshop workshop): OnAnIncident(apps, workshop, "incident-06")
    {
        [Fact]
        public async Task EachEvidenceOfLeasDatabaseErrorsIsReachable()
        {
            var leas = CustomersPurchase;

            await Shipments.Given([WorkshopRuns, .. Paid(leas)])
                .When(SendPackage(leas))
                .Then([], Ct);

            await LogsShow("{service_name=\"orders\"} |= \"it continues from its checkpoint\"", "Subscription '");
            await Eventually(async () =>
                (await Prometheus("sum({__name__=~\"ecommerce_order_revenue.*_sum\"})")).ShouldContain("value"));
            (await Sql($"select name, last_seq_id from {SchemaOf(Orders.Services)}.mt_event_progression"))
                .ShouldContain("order-statuses");
            NumberOf(await Sql(
                    $"select count(*) as rows from {SchemaOf(Orders.Services)}.mt_doc_orderstatusdocument where id = '{leas.OrderStream}'"),
                "rows").ShouldBe(1);
        }
    }
}
