using System.Diagnostics;
using Core.Commands;
using Core.Events;
using Core.Messaging;
using Core.RabbitMQ.Messaging;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Ogooreck.RabbitMQ;
using RabbitMQ.Client;
using Shouldly;
using Xunit;
using static Ogooreck.API.ApiSpecification;

namespace Core.RabbitMQ.Tests.Messaging;

public class RabbitMQMessageBusTests(RabbitMQContainerFixture rabbitMQ): BrokerMessageBusTests
{
    private readonly RabbitMQTestBroker broker = new(rabbitMQ);
    private readonly Dictionary<IMessageBus, ApiSpecification<RabbitMQBus>> apps = [];
    private readonly Dictionary<string, string> collectors = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override void AddBus(IServiceCollection services) =>
        services.AddRabbitMQMessageBus(RabbitMQBus.Configuration(rabbitMQ))
            .AddMessageBus(RabbitMQBus.Configuration(rabbitMQ));

    protected override async Task<IMessageBus> Build(ServiceCollection services)
    {
        var (app, bus) = await RabbitMQBus.Start(services);
        apps[bus] = app;

        var declaresOrders = services.Select(service => service.ImplementationInstance)
            .OfType<MessageChannel>()
            .Any(channel => channel.Name == Orders && !channel.OwnedByAnotherModule);
        if (declaresOrders && !collectors.ContainsKey(Orders))
            collectors[Orders] = await broker.CollectEverythingPublishedTo(Orders);

        return bus;
    }

    protected override Task Step(IMessageBus bus, Func<CancellationToken, Task> action) =>
        apps[bus].Given().When(Action(step => action(step.CancellationToken))).Then([], Ct);

    protected override async Task<IReadOnlyList<PublishedMessage>> PublishedTo(string channel, int count)
    {
        IReadOnlyList<PublishedMessage> published = (await broker.ReceiveAll(collectors[channel], count))
            .Select(message => new PublishedMessage(
                RabbitMQTestBroker.Header(message, RabbitMQMessageBus.TypeId),
                message.BasicProperties.MessageId,
                RabbitMQTestBroker.Header(message, MessageContext.CorrelationId),
                RabbitMQTestBroker.Header(message, MessageContext.CausationId),
                RabbitMQTestBroker.Header(message, "traceparent")))
            .ToList();
        published.Count.ShouldBe(count);

        return published;
    }

    protected override Task SendRaw(string? typeId, byte[] body) =>
        broker.Send(Orders, Key, typeId, body);

    [Fact]
    public async Task EveryDeclaredChannelIsADurableTopicExchangeAndEveryQueueIsADurableQuorumQueue()
    {
        await OrdersBus(_ => { });

        (await broker.ExchangeNames()).ShouldContain(Orders);
        (await broker.QueueNames()).ShouldContain(Orders);
        (await broker.BindingsOf(Orders)).ShouldBe([new RabbitMQTestBroker.Binding(Orders, Orders, "#")]);
        var exchange = await broker.Exchange(Orders);
        exchange.GetProperty("type").GetString().ShouldBe("topic");
        exchange.GetProperty("durable").GetBoolean().ShouldBeTrue();
        var queue = await broker.Queue(Orders);
        queue.GetProperty("type").GetString().ShouldBe("quorum");
        queue.GetProperty("durable").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task AChannelWithNoQueueIsStillAnExchange()
    {
        var lonely = $"lonely-{Id}";

        await NewBus([], [new MessageChannel(lonely)], [], _ => { });

        (await broker.ExchangeNames()).ShouldContain(lonely);
    }

    [Fact]
    public async Task PublishToAChannelOfRequestsWithNoQueueFails()
    {
        var requests = $"payments-{Id}-requests";
        var bus = await NewBus(
            [new MessageRoutes().RouteTarget<ConfirmOrder>(_ => requests)],
            [new MessageChannel(requests)],
            [],
            _ => { });

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            bus.Publish([new ConfirmOrder("order-1")], Ct));

        exception.Message.ShouldContain(requests);
    }

    [Fact]
    public async Task CommandsToChannelsOfRequestsAndInternalMessagesWithAQueueAreHandled()
    {
        var requests = $"payments-{Id}-requests";
        var @internal = $"payments-{Id}-internal";
        var canceled = new MessageCatcher();
        var bus = await NewBus(
            [
                new MessageRoutes()
                    .RouteTarget<ConfirmOrder>(_ => requests)
                    .RouteTarget<OrderCanceled>(_ => @internal)
            ],
            [new MessageChannel(requests), new MessageChannel(@internal)],
            [new MessageQueue(requests, requests, "#"), new MessageQueue(@internal, @internal, "#")],
            services => services
                .Subscribe<ConfirmOrder>(requests, Messages.Catch)
                .Subscribe<OrderCanceled>(@internal, canceled.Catch));

        await Publish(bus, new ConfirmOrder("order-1"), new OrderCanceled("order-1"));

        Messages.ShouldReceiveSingleMessage(new ConfirmOrder("order-1"));
        canceled.ShouldReceiveSingleMessage(new OrderCanceled("order-1"));
    }

    [Fact]
    public async Task PublishToAChannelOfResponsesWithNoQueueSucceeds()
    {
        var responses = $"payments-{Id}-responses";
        var bus = await NewBus(
            [new MessageRoutes().RouteTarget<OrderPlaced>(_ => responses)],
            [new MessageChannel(responses)],
            [],
            _ => { });

        await Publish(bus, new OrderPlaced("order-1"), new OrderPlaced("order-2"));
    }

    [Fact]
    public async Task PublishToAnExchangeDeletedOnTheBrokerFailsWithinThePublishTimeout()
    {
        var deleted = $"deleted-{Id}";
        var bus = await NewBus(
            [new MessageRoutes().RouteTarget<OrderPlaced>(_ => deleted)],
            [new MessageChannel(deleted)],
            [],
            _ => { });
        await Publish(bus, new OrderPlaced("order-1"));
        await broker.DeleteContaining(deleted);
        var startedAt = Stopwatch.GetTimestamp();

        await Should.ThrowAsync<Exception>(() => bus.Publish([new OrderPlaced("order-2")], Ct));

        Stopwatch.GetElapsedTime(startedAt).ShouldBeLessThan(RabbitMQBus.PublishTimeout);
    }

    [Fact]
    public async Task PublishedMessageIsPersistentAndWrittenUnderItsStableTypeName()
    {
        var bus = await OrdersBus(_ => { });

        await Publish(bus, new OrderPlaced("order-1"));

        var message = (await broker.ReceiveAll(collectors[Orders], 1)).ShouldHaveSingleItem();
        RabbitMQTestBroker.Header(message, RabbitMQMessageBus.TypeId).ShouldBe("test.OrderPlaced");
        message.BasicProperties.DeliveryMode.ShouldBe(DeliveryModes.Persistent);
        message.BasicProperties.ContentType.ShouldBe("application/json");
    }

    [Fact]
    public async Task AQueueBoundToAChannelDeclaredByALaterModuleGetsItsMessages()
    {
        var responses = $"payments-responses-{Id}";
        var responsesForOrders = $"orders-payments-responses-{Id}";
        var referenceId = Guid.NewGuid();
        var authorized = new PaymentAuthorized($"urn:ecommerce:order:{referenceId}", DateTimeOffset.UtcNow);
        var bus = await NewBus(
            [
                new MessageRoutes().Route<PaymentAuthorized>(_ =>
                    new RoutingTarget(responses, $"ecommerce.order.{referenceId}"))
            ],
            [new MessageChannel(responses)],
            [new MessageQueue(responsesForOrders, responses, "ecommerce.order.*")],
            services => services.Subscribe<PaymentAuthorized>(responsesForOrders, Messages.Catch));

        await Publish(bus, authorized);

        Messages.Published.ShouldContain(authorized);
    }

    [Fact]
    public async Task AnotherModulesChannelThatExistsIsPublishedToWithoutBeingCreated()
    {
        var payments = $"payments-requests-{Id}";
        var paymentsQueue = $"payments-{Id}";
        await NewBus([], [new MessageChannel(payments)], [new MessageQueue(paymentsQueue, payments, "#")], _ => { });
        var bus = await NewBus(
            [new MessageRoutes().RouteTarget<ConfirmOrder>(_ => payments)],
            [MessageChannel.OfAnotherModule(payments)],
            [],
            _ => { });

        await Publish(bus, new ConfirmOrder("order-1"));

        (await broker.ReceiveAll(paymentsQueue, 1)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task AnotherModulesChannelThatDoesNotExistFailsTheStartNamingIt()
    {
        var payments = $"payments-requests-{Id}";

        var exception = await Should.ThrowAsync<Exception>(() =>
            NewBus([], [MessageChannel.OfAnotherModule(payments)], [], _ => { }));

        exception.ToString().ShouldContain(payments);
        (await broker.ExchangeNames()).ShouldNotContain(payments);
    }

    [Fact]
    public void ARabbitMQBusSettingSelectsTheRabbitMQBus()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddRabbitMQMessageBus(RabbitMQBus.Configuration(rabbitMQ))
            .AddMessageBus(RabbitMQBus.Configuration(rabbitMQ))
            .BuildServiceProvider();

        var bus = provider.GetRequiredService<IMessageBus>();
        bus.ShouldBeOfType<RabbitMQMessageBus>();
        provider.GetRequiredService<IEventBus>().ShouldBeSameAs(bus);
        provider.GetRequiredService<ICommandBus>().ShouldBeSameAs(bus);
    }

    public override async ValueTask DisposeAsync()
    {
        foreach (var app in apps.Values)
            await app.DisposeAsync();
        await broker.DeleteContaining(Id);
        await broker.DisposeAsync();
        await base.DisposeAsync();
    }
}

public class RabbitMQBus
{
    public static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(10);

    public static readonly RabbitMQPlugin Plugin = RabbitMQPlugin.Decorating();

    public static IConfiguration Configuration(RabbitMQContainerFixture rabbitMQ) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:rabbitmq"] = rabbitMQ.ConnectionString.ToString(),
                ["Messaging:Bus"] = "rabbitmq",
                ["Messaging:RabbitMQ:PublishTimeout"] = PublishTimeout.ToString(),
                ["Messaging:Retry:InitialInterval"] = "00:00:00.010"
            })
            .Build();

    public static async Task<(ApiSpecification<RabbitMQBus> App, IMessageBus Bus)> Start(
        IServiceCollection services,
        params ISpecificationPlugin[] plugins
    )
    {
        var appServices = new AppServices();
        var app = BusTestApp<RabbitMQBus>.Specification(services).Use(Plugin).Use(appServices);
        foreach (var plugin in plugins)
            app = app.Use(plugin);
        try
        {
            await app.Given().When(Action(_ => Task.CompletedTask)).Then([], TestContext.Current.CancellationToken);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        return (app, appServices.Services.GetRequiredService<IMessageBus>());
    }
}
