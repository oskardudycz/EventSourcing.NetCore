using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using Core.Commands;
using Core.Events;
using Core.Kafka.Messaging;
using Core.Marten.Subscriptions.Faults;
using Core.Messaging;
using Core.Messaging.Faults;
using Core.Testing;
using Core.Testing.Messaging;
using Core.Testing.Subscriptions;
using Marten;
using Marten.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Ogooreck.Kafka;
using Ogooreck.Marten;
using OpenTelemetry;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests;

public sealed class ShopApps
{
    private readonly ISpecificationPlugin broker;
    private readonly Dictionary<string, Func<CancellationToken, Task>> catchUps = [];

    public ShopApps(string bus, Func<ShopApps, ISpecificationPlugin> broker,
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

    public string Bus { get; }

    public IReadOnlyDictionary<string, string?> Settings { get; }

    public Time Time { get; }

    public MessageFaults Faults { get; }

    public SubscriptionFaults SubscriptionFaults { get; }

    public Recorded<Observed> Published { get; } = new();

    public Recorded<KafkaMessage<string, byte[]>> ProducedToKafka =>
        (broker as KafkaPlugin<string, byte[]>)?.Published
        ?? throw new InvalidOperationException($"The shop on {Bus} does not produce to Kafka");

    public MessagesForCustomers Customers { get; } = new();

    public ConcurrentQueue<string> PaymentRepliesReadByOrders { get; } = new();

    private string? about;

    public void RecordOnlyMessagesAbout(string text) => about = text;

    private bool IsAbout(object message) =>
        about is not { } text || message.ToString()!.Contains(text, StringComparison.Ordinal);

    internal Observed Observe(KafkaMessage<string, byte[]> produced)
    {
        var headers = produced.Message.Headers;
        string? Header(string name) =>
            headers.TryGetLastBytes(name, out var value) ? Encoding.UTF8.GetString(value) : null;
        var typeName = Header(KafkaMessageBus.TypeId)!;
        var serializer = new[] { Carts.Services, Payments.Services, Shipments.Services, Orders.Services }
            .Select(services => services.GetRequiredService<MessageSerializer>())
            .First(serializer => serializer.IsKnown(typeName));

        return new Observed(serializer.Read(typeName, produced.Message.Value), Activity.Current?.Id,
            Header(KafkaMessageBus.MessageId), Header(MessageContext.CorrelationId), Header(MessageContext.CausationId));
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
            .Use(new PublishedThroughTheBus(this))
            .Use(new AppendedForCustomers(Customers))
            .Use(new MessageFaultsPlugin(Faults))
            .Use(new SubscriptionFaultsPlugin(SubscriptionFaults))
            .Use(new OtherAppsCatchUp(this, name));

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

    private sealed class PublishedThroughTheBus(ShopApps shop): ISpecificationPlugin
    {
        public void Register(SpecificationPluginRegistration registration)
        {
            registration.Services(services =>
            {
                var faultyTransport = services.LastOrDefault(service =>
                    service.ServiceType == typeof(IMessageBus) && Equals(service.ServiceKey, Core.Messaging.Faults.Config.Transport));
                if (faultyTransport != null)
                {
                    services.Add(ServiceDescriptor.KeyedSingleton<IMessageBus>(Core.Messaging.Faults.Config.Transport, (sp, key) =>
                        new RecordingMessageBus((IMessageBus)faultyTransport.KeyedImplementationFactory!(sp, key),
                            shop)));
                    return;
                }

                var transport = services.Last(service => service.ServiceType == typeof(IMessageBus));
                services.Add(ServiceDescriptor.Singleton<IMessageBus>(sp =>
                    new RecordingMessageBus((IMessageBus)Resolve(sp, transport), shop)));
            });
            registration.Recording(shop.Published, observed => observed, _ => Task.CompletedTask);
            registration.Publishing(async (request, ct) =>
            {
                using var activity = new Activity("publish").SetParentId(request.Traceparent).Start();
                await registration.AppServices.GetRequiredService<IMessageBus>().Publish(request.Messages, ct);
            });
        }

        private static object Resolve(IServiceProvider sp, ServiceDescriptor descriptor) =>
            descriptor.ImplementationInstance
            ?? descriptor.ImplementationFactory?.Invoke(sp)
            ?? ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
    }

    private sealed class AppendedForCustomers(MessagesForCustomers customers): ISpecificationPlugin
    {
        public void Register(SpecificationPluginRegistration registration) =>
            registration.Services(services =>
                services.ConfigureMarten(options => options.Listeners.Add(new Listener(customers))));

        private sealed class Listener(MessagesForCustomers customers): DocumentSessionListenerBase
        {
            public override Task AfterCommitAsync(IDocumentSession session, IChangeSet commit, CancellationToken token)
            {
                foreach (var @event in commit.GetEvents())
                    customers.Add(@event.Data, @event.GetHeader(MessageContext.CustomerId)?.ToString());

                return Task.CompletedTask;
            }
        }
    }

    private sealed class RecordingMessageBus(IMessageBus bus, ShopApps shop): IMessageBus, IEventBus, ICommandBus
    {
        public Task Publish(IReadOnlyList<object> messages, CancellationToken ct)
        {
            Record(messages, Baggage.Current.GetBaggage(MessageContext.CustomerId));
            return bus.Publish(messages, ct);
        }

        Task IEventBus.Publish(IMessageEnvelope @event, CancellationToken ct)
        {
            Record([@event.Message],
                @event.Metadata.CustomerId ?? Baggage.Current.GetBaggage(MessageContext.CustomerId));
            return ((IEventBus)bus).Publish(@event, ct);
        }

        Task ICommandBus.Send<TCommand>(TCommand command, CancellationToken ct)
        {
            Record([command], Baggage.Current.GetBaggage(MessageContext.CustomerId));
            return ((ICommandBus)bus).Send(command, ct);
        }

        private void Record(IReadOnlyList<object> messages, string? customerId)
        {
            foreach (var message in messages)
            {
                if (shop.IsAbout(message))
                    shop.Published.Add(new Observed(message, Activity.Current?.Id));
                shop.Customers.Add(message, customerId);
            }
        }
    }
}

public sealed class MessagesForCustomers
{
    private readonly List<(object Message, string? CustomerId)> published = [];

    public int Count
    {
        get
        {
            lock (published)
                return published.Count;
        }
    }

    public void Add(object message, string? customerId)
    {
        lock (published)
            published.Add((message, customerId));
    }

    public IReadOnlyList<(object Message, string? CustomerId)> Since(int position)
    {
        lock (published)
            return published.Skip(position).ToList();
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
