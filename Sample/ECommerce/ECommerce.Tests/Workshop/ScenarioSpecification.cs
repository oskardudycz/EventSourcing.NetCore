extern alias orders;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using Core.Messaging;
using Core.Messaging.Faults;
using ECommerce.Workshop;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Ogooreck.API;
using Ogooreck.Marten;
using Xunit;
using static ECommerce.Tests.Purchase.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;
using CartMessages = Carts.Messaging;
using OrderMessages = Orders.Messaging;
using OrderRequests = ECommerce.Tests.Purchase.OrderRequests;
using PaymentMessages = Payments.Messaging;
using ShipmentMessages = Shipments.Messaging;
using ShipmentRequests = ECommerce.Tests.Purchase.ShipmentRequests;
using ShoppingCartRequests = ECommerce.Tests.Purchase.ShoppingCartRequests;

namespace ECommerce.Tests.Workshop;

[Trait("Category", "SkipCI")]
public abstract class ScenarioSpecification(ECommerceApps apps): IAsyncLifetime
{
    protected const string Card = AppHost.SandboxRequests.CardThatPays;

    private static readonly NpgsqlDataSource Database =
        NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("ConnectionStrings__orders")!);

    protected readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    protected readonly DateTimeOffset StartedAt = DateTimeOffset.UtcNow.AddSeconds(-1);

    static ScenarioSpecification() => RecordedSpans.Start();

    protected ECommerceApps Apps => apps;

    protected virtual ShopApps Shop => apps.OnKafka;

    protected CartsApi Carts => Shop.Carts;

    protected OrdersApi Orders => Shop.Orders;

    protected PaymentsApi Payments => Shop.Payments;

    protected ShipmentsApi Shipments => Shop.Shipments;

    protected Time Time => Shop.Time;

    protected ApiSpecification<orders::Program> OrdersNotWaitingForTheirStatuses =>
        Orders.With(spec => spec.Use(new MartenPlugin().NotWaitingFor("order-statuses")));

    protected FaultTimings Timings => Carts.Services.GetRequiredService<FaultTimings>();

    protected FaultyMessageBus FaultyBusOf(IServiceProvider app) => app.GetRequiredService<FaultyMessageBus>();

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public virtual async ValueTask DisposeAsync()
    {
        await Carts.Given().When(TheWorkshopStops()).Then([], Ct);
        foreach (var app in new[] { Carts.Services, Orders.Services, Payments.Services, Shipments.Services })
            if (app.GetService<IConsumersPerQueue>() is { ConsumersPerQueue: not 1 } consumers)
                await consumers.SwitchConsumersPerQueue(1, Ct);
    }

    protected TestStep TheWorkshopRuns(string scenario) => WorkshopRequests.TheWorkshopRuns(Shop, scenario);

    protected TestStep TheWorkshopStops() => WorkshopRequests.TheWorkshopRuns(Shop, null);

    protected static Scenario.NamedCustomer Customer(string scenario, string name) =>
        Scenarios.Named(scenario).Customer(name)!;

    protected static TestStep Attempting<TProgram>(ApiSpecification<TProgram> api, TestStep step)
        where TProgram : class =>
        On(api, Attempt(step));

    public sealed record Purchase(Guid CustomerId, IReadOnlyList<Guid> ProductIds, int CartNumber)
    {
        public Purchase(Guid customerId) : this(customerId, [Guid.NewGuid(), Guid.NewGuid()], 1)
        {
        }

        public Purchase Nth(int cartNumber) => this with { CartNumber = cartNumber };

        public Purchase Of(params Guid[] productIds) => this with { ProductIds = productIds };

        public CartMessages.ShoppingCartId CartId => CartMessages.ShoppingCartId.Of(CustomerId, CartNumber);

        public OrderMessages.OrderId OrderId => OrderMessages.OrderId.DerivedFrom(CartId.Value);

        public PaymentMessages.PaymentId PaymentId => PaymentMessages.PaymentId.DerivedFrom(OrderId.Value);

        public PaymentMessages.PaymentId RetriedPaymentId => PaymentMessages.PaymentId.DerivedFrom(OrderId.Value, 2);

        public ShipmentMessages.ShipmentId ShipmentId => ShipmentMessages.ShipmentId.DerivedFrom(OrderId.Value);

        public string CartStream => CartId.Value;

        public string OrderStream => $"Order-{OrderId.Tail}";

        public string PaymentStream => PaymentId.Value;

        public string ShipmentStream => ShipmentId.Value;

        public IReadOnlyList<string> Streams => [CartStream, OrderStream, PaymentStream, ShipmentStream];
    }

    protected static Purchase AnotherCustomersPurchase() => new(Guid.NewGuid());

    protected async Task<Purchase> PurchaseOf(Scenario.NamedCustomer customer)
    {
        var carts = await Scalar<long>(
            $"select count(distinct stream_id) from {SchemaOf(Carts.Services)}.mt_events where stream_id like $1",
            $"urn:ecommerce:cart:{customer.Id}-%");

        return new Purchase(customer.Id).Nth((int)carts + 1);
    }

    protected TestStep[] Cart(Purchase purchase) =>
        purchase.ProductIds.Select(productId => On(Carts, AddProductItem(purchase.CustomerId, productId, 1)))
            .ToArray();

    protected static TestStep CheckOut(Purchase purchase) =>
        ShoppingCartRequests.CheckOut(purchase.CustomerId, WeakETag(purchase.ProductIds.Count));

    protected TestStep[] CheckedOut(Purchase purchase) => [.. Cart(purchase), On(Carts, CheckOut(purchase))];

    protected static TestStep PayNow(Purchase purchase) =>
        OrderRequests.PayNow(purchase.CustomerId, purchase.OrderId, purchase.PaymentId);

    protected TestStep[] WaitingForThePayment(Purchase purchase) =>
        [.. CheckedOut(purchase), On(Orders, PayNow(purchase))];

    protected static TestStep PayOnTheCheckoutPage(PaymentMessages.PaymentId paymentId) =>
        Post($"/sandbox/checkout/{paymentId.Tail}",
            new FormUrlEncodedContent([new KeyValuePair<string, string>("cardNumber", Card)]));

    protected TestStep[] Paid(Purchase purchase) =>
        [.. WaitingForThePayment(purchase), On(Payments, PayOnTheCheckoutPage(purchase.PaymentId))];

    protected static TestStep SendPackage(Purchase purchase) =>
        Post($"{ShipmentRequests.Warehouse}/shipments/{purchase.ShipmentId.Tail}/send");

    protected static TestStep DeliverPackage(Purchase purchase) =>
        Post($"{ShipmentRequests.Warehouse}/shipments/{purchase.ShipmentId.Tail}/deliver");

    protected static TestStep RejectPackage(Purchase purchase) =>
        Post($"{ShipmentRequests.Warehouse}/shipments/{purchase.ShipmentId.Tail}/reject");

    protected TestStep[] Completed(Purchase purchase) => [.. Paid(purchase), On(Shipments, SendPackage(purchase))];

    protected TestStep SwitchFault(string id, bool on) => On(Carts, WorkshopRequests.SwitchFault(id, on));

    protected TestStep SwitchTwoConsumersPerQueue(bool on) =>
        On(Carts, WorkshopRequests.SwitchTwoConsumersPerQueue(on));

    protected OrderMessages.RecordOrderPaymentAuthorization AuthorizationRecordedFor(Purchase purchase) =>
        new(purchase.OrderId.Value, purchase.PaymentId.Value, Time.Now);

    protected CartMessages.ShoppingCartCheckedOut CheckedOutMessageOf(Purchase purchase) =>
        new(purchase.CartId.Value, purchase.CustomerId,
            purchase.ProductIds.Select(id => new CartMessages.PricedProductItem(new(id, 1), DefaultPrices.UnitPrice))
                .ToArray(),
            purchase.ProductIds.Count * DefaultPrices.UnitPrice, Time.Now);

    protected OrderMessages.ReserveStock StockReservationOf(Purchase purchase) =>
        new(purchase.OrderId.Value,
            purchase.ProductIds.Select(id => new OrderMessages.ProductItem(id, 1)).ToArray(), null, null);

    public sealed record StoredEvent(
        string StreamId,
        long Version,
        long SeqId,
        string Type,
        string MessageId,
        string? CorrelationId,
        string? CausationId,
        string Data,
        DateTimeOffset Timestamp);

    protected static string SchemaOf(IServiceProvider app) =>
        app.GetRequiredService<IDocumentStore>().Options.Events.DatabaseSchemaName;

    protected IReadOnlyList<string> Schemas =>
    [
        SchemaOf(Carts.Services), SchemaOf(Orders.Services), SchemaOf(Payments.Services),
        SchemaOf(Shipments.Services)
    ];

    protected async Task<IReadOnlyList<StoredEvent>> EventsOf(Purchase purchase) =>
        await EventsIn(purchase.Streams.ToArray());

    protected async Task<IReadOnlyList<StoredEvent>> EventsOf(Purchase purchase, string type) =>
        (await EventsOf(purchase)).Where(@event => @event.Type == type).ToList();

    protected async Task<IReadOnlyList<StoredEvent>> StreamOf(string streamId) =>
        (await EventsIn([streamId])).OrderBy(@event => @event.Version).ToList();

    private async Task<IReadOnlyList<StoredEvent>> EventsIn(string[] streams)
    {
        var events = new List<StoredEvent>();
        foreach (var schema in Schemas)
            events.AddRange((await Stored(
                    $"""
                     select stream_id, version, seq_id, type, id::text as message_id, correlation_id, causation_id,
                            data::text as data, timestamp
                     from {schema}.mt_events where stream_id = any($1)
                     """, (object)streams))
                .Select(row => new StoredEvent(
                    (string)row["stream_id"]!, (long)row["version"]!, (long)row["seq_id"]!,
                    PascalCase((string)row["type"]!), (string)row["message_id"]!, row["correlation_id"] as string,
                    row["causation_id"] as string, (string)row["data"]!, (DateTimeOffset)(DateTime)row["timestamp"]!)));

        return events.OrderBy(@event => @event.Timestamp).ThenBy(@event => @event.SeqId).ToList();
    }

    protected static IReadOnlyList<string> TypesOf(IEnumerable<StoredEvent> events) =>
        events.Select(@event => @event.Type).ToList();

    protected static JsonElement DataOf(IEnumerable<StoredEvent> events, string type) =>
        JsonDocument.Parse(events.FirstOrDefault(@event => @event.Type == type)?.Data
                           ?? throw new Xunit.Sdk.XunitException($"No {type}")).RootElement;

    protected static string? CorrelationIdOf(IEnumerable<StoredEvent> events, string type) =>
        (events.FirstOrDefault(@event => @event.Type == type)
         ?? throw new Xunit.Sdk.XunitException($"No {type}")).CorrelationId;

    protected static string? Field(JsonElement data, string name) =>
        data.EnumerateObject().FirstOrDefault(property =>
            string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)).Value.ToString();

    private static string PascalCase(string type) =>
        string.Concat(type.Split('_').Select(word => char.ToUpperInvariant(word[0]) + word[1..]));

    protected static async Task<IReadOnlyList<Dictionary<string, object?>>> Stored(string sql,
        params object[] parameters)
    {
        await using var command = Database.CreateCommand(sql);
        foreach (var parameter in parameters)
            command.Parameters.Add(new NpgsqlParameter { Value = parameter });

        var rows = new List<Dictionary<string, object?>>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = new Dictionary<string, object?>();
            for (var column = 0; column < reader.FieldCount; column++)
                row[reader.GetName(column)] = reader.IsDBNull(column) ? null : reader.GetValue(column);
            rows.Add(row);
        }

        return rows;
    }

    protected static async Task<T> Scalar<T>(string sql, params object[] parameters) =>
        (T)Convert.ChangeType((await Stored(sql, parameters)).Single().Values.Single()!, typeof(T));

    protected async Task<IReadOnlyList<Dictionary<string, object?>>> DeadLettersOf(string subscription) =>
        await Stored(
            $"select data::text as data from {SchemaOf(Orders.Services)}.mt_doc_deadletterevent where data::text like $1",
            $"%{subscription}%");

    protected async Task<Dictionary<string, long>> CheckpointsOf(IServiceProvider app) =>
        (await Stored($"select name, last_seq_id from {SchemaOf(app)}.mt_event_progression"))
        .ToDictionary(row => (string)row["name"]!, row => (long)row["last_seq_id"]!);

    private readonly DateTime startedAt = DateTime.UtcNow;

    protected IReadOnlyList<Activity> Spans => RecordedSpans.All.Where(span => span.StartTimeUtc >= startedAt).ToList();

    protected static string? Attribute(Activity span, string name) => span.GetTagItem(name)?.ToString();

    protected IReadOnlyList<Activity> SpansOf(Purchase purchase) =>
        Spans.Where(span => Attribute(span, MessageContext.CustomerId) == purchase.CustomerId.ToString()).ToList();

    protected IReadOnlyList<Activity> SpansNamed(Purchase purchase, string name) =>
        SpansOf(purchase).Where(span => span.DisplayName == name).ToList();

    protected Activity SpanNamed(Purchase purchase, string name) =>
        SpansNamed(purchase, name).LastOrDefault() ?? throw new Xunit.Sdk.XunitException($"No span {name}");

    protected IReadOnlyList<Activity> Handlings(Purchase purchase, string messageType, string queue) =>
        SpansOf(purchase)
            .Where(span => span.DisplayName == $"handle {messageType}")
            .Where(span => Attribute(span, "messaging.destination.name") == queue)
            .ToList();

    protected Activity Handling(Purchase purchase, string messageType, string queue) =>
        Handlings(purchase, messageType, queue).LastOrDefault()
        ?? throw new Xunit.Sdk.XunitException($"No handling of {messageType} on {queue}");

    protected IReadOnlyList<(string Before, string After)> CommandsHandled(string stream, string commandType) =>
        Spans.Where(span => span.DisplayName == "command.handle")
            .Where(span => Attribute(span, "eventdriven.command.type") == commandType)
            .Where(span => Attribute(span, "eventdriven.stream.name") == stream)
            .OrderBy(span => span.StartTimeUtc)
            .Select(span => (Attribute(span, "eventdriven.stream.version.before") ?? "",
                Attribute(span, "eventdriven.stream.version.after") ?? ""))
            .ToList();

    protected IReadOnlyList<Activity> FailedSpans =>
        Spans.Where(span => span.StartTimeUtc >= StartedAt.UtcDateTime && span.Status == ActivityStatusCode.Error)
            .ToList();

    protected static IReadOnlyList<string> ExceptionsOf(Activity span) =>
        span.Events.Where(@event => @event.Name == "exception")
            .Select(@event => string.Join("\n", @event.Tags
                .Where(tag => tag.Key is "exception.message" or "exception.stacktrace" or "exception.type")
                .Select(tag => tag.Value?.ToString())))
            .ToList();

    protected static IReadOnlyList<ConsumeResult<string, byte[]>> RecordsOf(string topic) =>
        KafkaTopics.RecordsOf(topic);

    protected static IReadOnlyList<ConsumeResult<string, byte[]>> RecordsAbout(string topic, string text) =>
        RecordsOf(topic).Where(record => Encoding.UTF8.GetString(record.Message.Value).Contains(text)).ToList();

    protected static string? Header(ConsumeResult<string, byte[]> record, string name) =>
        record.Message.Headers?.TryGetLastBytes(name, out var value) == true ? Encoding.UTF8.GetString(value) : null;
}

public static class RecordedSpans
{
    private static readonly ConcurrentQueue<Activity> Stopped = new();
    private static ActivityListener? listener;

    public static IReadOnlyList<Activity> All => Stopped.ToList();

    public static void Start()
    {
        if (listener != null)
            return;

        listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = Stopped.Enqueue
        };
        ActivitySource.AddActivityListener(listener);
    }
}

public static class KafkaTopics
{
    public static IReadOnlyList<ConsumeResult<string, byte[]>> RecordsOf(string topic)
    {
        var bootstrapServers = Environment.GetEnvironmentVariable("ConnectionStrings__kafka")!;
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = bootstrapServers }).Build();
        var metadata = admin.GetMetadata(topic, TimeSpan.FromSeconds(10)).Topics.Single();
        if (metadata.Error.IsError)
            return [];

        using var consumer = new ConsumerBuilder<string, byte[]>(new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId = $"scenario-tests-{Guid.NewGuid():N}",
            EnableAutoCommit = false
        }).Build();

        var records = new List<ConsumeResult<string, byte[]>>();
        foreach (var partition in metadata.Partitions.Select(partition => new TopicPartition(topic, partition.PartitionId)))
        {
            var end = consumer.QueryWatermarkOffsets(partition, TimeSpan.FromSeconds(10)).High;
            if (end == 0)
                continue;

            consumer.Assign(new TopicPartitionOffset(partition, Offset.Beginning));
            while (consumer.Consume(TimeSpan.FromSeconds(10)) is { } record)
            {
                records.Add(record);
                if (record.Offset.Value >= end - 1)
                    break;
            }
        }

        return records;
    }
}
