using System.Collections.Concurrent;
using System.Diagnostics;
using Core.Marten.Subscriptions.Faults;
using Core.Messaging;
using Core.Messaging.Faults;
using Core.Testing;
using Core.Testing.Messaging;
using Core.Testing.Subscriptions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Ogooreck.Kafka;
using Ogooreck.Marten;
using Ogooreck.RabbitMQ;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests;

public sealed class ShopApps
{
    private static readonly MessageHeaders Headers = new() { MessageType = "__TypeId__" };

    private readonly ISpecificationPlugin broker;
    private readonly Dictionary<string, Func<CancellationToken, Task>> catchUps = [];

    private ShopApps(string bus, Func<ShopApps, ISpecificationPlugin> broker,
        IReadOnlyDictionary<string, string?>? settings = null)
    {
        Bus = bus;
        Settings = settings ?? new Dictionary<string, string?>();
        this.broker = broker(this);
        Time = new Time(this);
        Faults = new MessageFaults(Time.Clock);
        SubscriptionFaults = new SubscriptionFaults(Time.Clock);
        Carts = new CartsApi(this);
        Payments = new PaymentsApi(this);
        Shipments = new ShipmentsApi(this);
        Orders = new OrdersApi(this);
        catchUps["carts"] = ct => NothingHappens(Carts, ct);
        catchUps["payments"] = ct => NothingHappens(Payments, ct);
        catchUps["shipments"] = ct => NothingHappens(Shipments, ct);
        catchUps["orders"] = ct => NothingHappens(Orders, ct);
    }

    public static ShopApps OnKafka(IReadOnlyDictionary<string, string?>? settings = null) =>
        new("kafka", shop => KafkaPlugin.Decorating<string, byte[]>()
            .Headers(Headers)
            .Json(MessageSerializer.JsonOptions)
            .MessageTypes(shop.MessageType), settings);

    public static ShopApps OnRabbitMQ(IReadOnlyDictionary<string, string?>? settings = null) =>
        new("rabbitmq", shop => RabbitMQPlugin.Decorating()
            .Headers(Headers)
            .Json(MessageSerializer.JsonOptions)
            .MessageTypes(shop.MessageType), settings);

    public string Bus { get; }

    public IReadOnlyDictionary<string, string?> Settings { get; }

    public Time Time { get; }

    public MessageFaults Faults { get; }

    public SubscriptionFaults SubscriptionFaults { get; }

    public Recorded<KafkaMessage<string, byte[]>> ProducedToKafka =>
        (broker as KafkaPlugin<string, byte[]>)?.Published
        ?? throw new InvalidOperationException($"The shop on {Bus} does not produce to Kafka");

    public ConcurrentQueue<string> PaymentRepliesReadByOrders { get; } = new();

    private Type? MessageType(string typeName)
    {
        var owner = typeName.Split(':')[0] switch
        {
            "shopping_carts" => Carts.Services,
            "orders" => Orders.Services,
            "payments" => Payments.Services,
            "shipments" => Shipments.Services,
            _ => null
        };

        IServiceProvider[] modules = owner is not null
            ? [owner, Carts.Services, Orders.Services, Payments.Services, Shipments.Services]
            : [Carts.Services, Orders.Services, Payments.Services, Shipments.Services];

        return modules
            .Select(services => services.GetRequiredService<MessageSerializer>().TypeMapper.ToType(typeName))
            .FirstOrDefault(type => type is not null);
    }

    public CartsApi Carts { get; }

    public PaymentsApi Payments { get; }

    public ShipmentsApi Shipments { get; }

    public OrdersApi Orders { get; }

    public async Task Start(CancellationToken ct)
    {
        await NothingHappens(Carts, ct);
        await NothingHappens(Payments, ct);
        await NothingHappens(Shipments, ct);
        await NothingHappens(Orders, ct);
    }

    public async ValueTask DisposeAsync()
    {
        await Orders.DisposeAsync();
        await Shipments.DisposeAsync();
        await Payments.DisposeAsync();
        await Carts.DisposeAsync();
    }

    internal ApiSpecification<TProgram> Plugged<TProgram>(
        ApiSpecification<TProgram> app,
        string name,
        MartenPlugin? marten = null
    )
        where TProgram : class =>
        app.Use(broker)
            .Use(marten ?? new MartenPlugin())
            .Use(new MessageFaultsPlugin(Faults))
            .Use(new SubscriptionFaultsPlugin(SubscriptionFaults))
            .Use(new OtherAppsCatchUp(this, name))
            .PublishingWith<IMessageBus>(async (bus, request, ct) =>
            {
                using var activity = new Activity("publish").SetParentId(request.Traceparent).Start();
                await bus.Publish(request.Messages, ct);
            });

    private Task CatchUpExcept(string name, CancellationToken ct) =>
        Task.WhenAll(catchUps.Where(app => app.Key != name).Select(app => app.Value(ct)));

    private static Task NothingHappens<TProgram>(ApiSpecification<TProgram> app, CancellationToken ct)
        where TProgram : class =>
        app.Given().When(Action(_ => Task.CompletedTask)).Then([], ct);

    private sealed class OtherAppsCatchUp(ShopApps shop, string name): ISpecificationPlugin
    {
        private static readonly AsyncLocal<bool> CatchingUp = new();

        public void Register(SpecificationPluginRegistration registration) =>
            registration.CatchUp(async ct =>
            {
                if (CatchingUp.Value)
                    return;

                CatchingUp.Value = true;
                await shop.CatchUpExcept(name, ct);
            });
    }
}

public class ShopAppFactory<TProgram>(ShopApps shop): TestWebApplicationFactory<TProgram>(shop.Bus)
    where TProgram : class
{
    protected ShopApps Shop => shop;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder
            .UseSetting("Workers:Scheduled", "false")
            .UseSetting("Messaging:Retry:InitialInterval", "00:00:00.100")
            .UseSetting("Messaging:Kafka:Consumer:fetch.wait.max.ms", "10")
            .ConfigureTestServices(services => services.AddSingleton(shop.Time.Clock));
        if (shop.Settings.Count > 0)
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>(shop.Settings) { ["OTEL_SERVICE_NAME"] = ServiceName }));
    }

    private static string ServiceName =>
        typeof(TProgram).Assembly.GetName().Name!.Split('.')[0].ToLowerInvariant();
}
