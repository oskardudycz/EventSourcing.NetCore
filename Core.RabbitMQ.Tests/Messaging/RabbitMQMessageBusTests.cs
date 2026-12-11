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

    protected override void AddBus(IServiceCollection services, IReadOnlyList<Listener> listeners) =>
        services.AddRabbitMQMessageBus(RabbitMQBus.Configuration(rabbitMQ), queues => RabbitMQBus.Listen(queues, listeners))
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
            [new Listener(requests, requests), new Listener(@internal, @internal)],
            services => services
                .AddMessageHandler<ConfirmOrder>(Messages.Catch)
                .AddMessageHandler<OrderCanceled>(canceled.Catch));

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
    public async Task AQueueBoundWithAKeyPatternGetsTheMessagesWhoseKeysMatchIt()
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
            [new Listener(responsesForOrders, responses, "ecommerce.order.*")],
            services => services.AddMessageHandler<PaymentAuthorized>(Messages.Catch));

        await Publish(bus, authorized);

        Messages.Published.ShouldContain(authorized);
    }

    [Fact]
    public async Task AnotherModulesChannelThatExistsIsPublishedToWithoutBeingCreated()
    {
        var payments = $"payments-requests-{Id}";
        await NewBus([], [new MessageChannel(payments)], [], _ => { });
        var collector = await broker.CollectEverythingPublishedTo(payments);
        var bus = await NewBus(
            [new MessageRoutes().RouteTarget<ConfirmOrder>(_ => payments)],
            [MessageChannel.OfAnotherModule(payments)],
            [],
            _ => { });

        await Publish(bus, new ConfirmOrder("order-1"));

        (await broker.ReceiveAll(collector, 1)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task AQueueOnAnotherModulesChannelGetsItsMessagesOnceTheOwnerCreatesTheChannel()
    {
        var responses = $"payments-responses-{Id}";
        var responsesForOrders = $"orders-payments-responses-{Id}";
        await NewBus([], [], [new Listener(responsesForOrders, responses)],
            services => services.AddMessageHandler<OrderPlaced>(Messages.Catch));
        (await broker.ExchangeNames()).ShouldNotContain(name => name.Contains(responses));
        (await broker.QueueNames()).ShouldNotContain(name => name.StartsWith(responsesForOrders));

        var payments = await NewBus(
            [new MessageRoutes().RouteTarget<OrderPlaced>(_ => responses)],
            [new MessageChannel(responses)],
            [],
            _ => { });
        await QueueBound(responsesForOrders, responses);
        await Publish(payments, new OrderPlaced("order-1"));

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task PublishToAnotherModulesChannelThatDoesNotExistFailsNamingItAndDoesNotCreateIt()
    {
        var payments = $"payments-requests-{Id}";
        var bus = await NewBus(
            [new MessageRoutes().RouteTarget<ConfirmOrder>(_ => payments)],
            [MessageChannel.OfAnotherModule(payments)],
            [],
            _ => { });

        var exception = await Should.ThrowAsync<Exception>(() => bus.Publish([new ConfirmOrder("order-1")], Ct));

        exception.ToString().ShouldContain(payments);
        (await broker.ExchangeNames()).ShouldNotContain(payments);
    }

    [Fact]
    public async Task AnAppWhoseBrokerIsDownStartsAndItsPublishFailsWithinThePublishTimeout()
    {
        var publishTimeout = TimeSpan.FromSeconds(2);
        var configuration = new ConfigurationBuilder()
            .AddConfiguration(RabbitMQBus.Configuration(rabbitMQ))
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:rabbitmq"] = "amqp://guest:guest@localhost:1",
                ["Messaging:RabbitMQ:PublishTimeout"] = publishTimeout.ToString()
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging().AddSingleton(Mapping()).AddSingleton(OrdersRoutes())
            .AddSingleton(new MessageChannel(Orders))
            .AddRabbitMQMessageBus(configuration)
            .AddMessageBus(configuration);
        var appServices = new AppServices();
        await using var app = BusTestApp<RabbitMQBus>.Specification(services).Use(appServices);

        await app.Given().When(Action(_ => Task.CompletedTask)).Then([], Ct);

        var bus = appServices.Services.GetRequiredService<IMessageBus>();
        var startedAt = Stopwatch.GetTimestamp();
        var exception = await Should.ThrowAsync<TimeoutException>(() =>
            bus.Publish([new OrderPlaced("order-1")], Ct));
        exception.Message.ShouldContain(Orders);
        Stopwatch.GetElapsedTime(startedAt).ShouldBeLessThan(publishTimeout * 2);
    }

    private async Task QueueBound(string queue, string exchange)
    {
        while (!(await broker.QueueNames()).Contains(queue)
               || !(await broker.BindingsOf(queue)).Any(binding => binding.Source == exchange))
            await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
    }

    [Fact]
    public async Task StoppingAfterTheConnectionCloses_FinishesWithoutError()
    {
        var queue = $"closing-{Id}";
        var services = new ServiceCollection();
        services.AddLogging().AddSingleton(Mapping()).AddSingleton(OrdersRoutes())
            .AddSingleton(new MessageChannel(Orders))
            .AddRabbitMQMessageBus(RabbitMQBus.Configuration(rabbitMQ),
                queues => RabbitMQBus.Listen(queues, [new Listener(queue, Orders)]))
            .AddMessageBus(RabbitMQBus.Configuration(rabbitMQ))
            .AddMessageHandler<OrderPlaced>(Messages.Catch);
        var appServices = new AppServices();
        await using var app = BusTestApp<RabbitMQBus>.Specification(services).Use(appServices);
        await app.Given().When(Action(_ => Task.CompletedTask)).Then([], Ct);

        var bus = (RabbitMQMessageBus)appServices.Services.GetRequiredService<IMessageBus>();
        await bus.WaitUntilStarted(Ct);
        var connection = appServices.Services.GetRequiredService<RabbitMQConnection>().Connection;
        var close = connection.CloseAsync(Ct);
        var stop = bus.StopAsync(Ct);

        await Task.WhenAll(close, stop);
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

    public static void Listen(RabbitMQQueues queues, IEnumerable<MessageBusTests.Listener> listeners)
    {
        foreach (var listener in listeners)
            queues.Queue(listener.Name, listener.Channel, listener.Pattern);
    }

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
        IMessageBus bus;
        try
        {
            await app.Given().When(Action(_ => Task.CompletedTask)).Then([], TestContext.Current.CancellationToken);
            bus = appServices.Services.GetRequiredService<IMessageBus>();
            await appServices.Services.GetRequiredService<RabbitMQMessageBus>()
                .WaitUntilStarted(TestContext.Current.CancellationToken);
            await app.Given().When(Action(_ => Task.CompletedTask)).Then([], TestContext.Current.CancellationToken);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }

        return (app, bus);
    }
}
