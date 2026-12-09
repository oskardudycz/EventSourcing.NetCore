using System.Diagnostics;
using Confluent.Kafka;
using Core.Commands;
using Core.Events;
using Core.Kafka.Messaging;
using Core.Messaging;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Ogooreck.API;
using Ogooreck.Kafka;
using Shouldly;
using Xunit;
using static Ogooreck.API.ApiSpecification;

namespace Core.Kafka.Tests.Messaging;

public class KafkaMessageBusTests(KafkaContainerFixture kafka): BrokerMessageBusTests
{
    private readonly Dictionary<IMessageBus, ApiSpecification<KafkaBus>> apps = [];
    private readonly Dictionary<string, string?> settings = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override void AddBus(IServiceCollection services, IReadOnlyList<Listener> listeners)
    {
        var configuration = new ConfigurationBuilder()
            .AddConfiguration(KafkaBus.Configuration(kafka))
            .AddInMemoryCollection(settings)
            .Build();
        services.AddKafkaMessageBus(configuration, groups => KafkaBus.Listen(groups, listeners))
            .AddMessageBus(configuration);
    }


    protected override async Task<IMessageBus> Build(ServiceCollection services)
    {
        var (app, bus) = await KafkaBus.Start(services);
        apps[bus] = app;
        return bus;
    }

    protected override Task Step(IMessageBus bus, Func<CancellationToken, Task> action) =>
        apps[bus].Given().When(Action(step => action(step.CancellationToken))).Then([], Ct);

    protected override Task<IReadOnlyList<PublishedMessage>> PublishedTo(string channel, int count)
    {
        IReadOnlyList<PublishedMessage> published = KafkaTestTopics.RecordsOf(kafka.BootstrapServers, channel)
            .Select(record => new PublishedMessage(
                KafkaTestTopics.Header(record, KafkaMessageBus.TypeId),
                KafkaTestTopics.Header(record, KafkaMessageBus.MessageId),
                KafkaTestTopics.Header(record, MessageContext.CorrelationId),
                KafkaTestTopics.Header(record, MessageContext.CausationId),
                KafkaTestTopics.Header(record, "traceparent")))
            .ToList();
        published.Count.ShouldBe(count);

        return Task.FromResult(published);
    }

    protected override Task SendRaw(string? typeId, byte[] body) =>
        KafkaBus.SendRaw(kafka, Orders, Key, typeId, body);

    [Fact]
    public async Task PublishToAChannelWithNoConsumerGroupSucceedsAndKeepsTheMessages()
    {
        var responses = $"payments-{Id}-responses";
        var bus = await NewBus(
            [new MessageRoutes().RouteTarget<OrderPlaced>(_ => responses)],
            [new MessageChannel(responses)],
            [],
            _ => { });

        await Publish(bus, new OrderPlaced("order-1"), new OrderPlaced("order-2"));

        KafkaTestTopics.RecordsOf(kafka.BootstrapServers, responses).Count.ShouldBe(2);
    }

    [Fact]
    public async Task EveryDeclaredChannelIsATopicWithThreePartitionsAndOneReplica()
    {
        await OrdersBus(_ => { });

        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = kafka.BootstrapServers })
            .Build();
        var partitions = admin.GetMetadata(Orders, TimeSpan.FromSeconds(10)).Topics.Single().Partitions;
        partitions.Count.ShouldBe(3);
        partitions.ShouldAllBe(partition => partition.Replicas.Length == 1);
    }

    [Fact]
    public void ProducerTimeoutsFitInsideThePublishTimeout()
    {
        var options = KafkaMessageBusOptions.From(KafkaBus.Configuration(kafka));

        var producer = options.ProducerConfig();

        TimeSpan.FromMilliseconds(producer.MessageTimeoutMs!.Value).ShouldBeLessThan(options.PublishTimeout);
        producer.MessageTimeoutMs.Value.ShouldBeGreaterThanOrEqualTo(producer.RequestTimeoutMs!.Value);
    }

    [Fact]
    public async Task BrokerDoesNotCreateATopicThatAProducerSendsToWithoutDeclaringIt()
    {
        var undeclared = $"undeclared-{Id}";
        using var producer = new ProducerBuilder<string, byte[]>(
            new ProducerConfig { BootstrapServers = kafka.BootstrapServers, MessageTimeoutMs = 3000 }
        ).Build();

        await Should.ThrowAsync<ProduceException<string, byte[]>>(() =>
            producer.ProduceAsync(undeclared, new Message<string, byte[]> { Key = Key, Value = [] }, Ct));

        KafkaTestTopics.NamesContaining(kafka.BootstrapServers, undeclared).ShouldBeEmpty();
    }

    [Fact]
    public async Task PublishToAnUndeclaredChannelFailsAndCreatesNoTopic()
    {
        var undeclared = $"undeclared-{Id}";
        var bus = await NewBus([new MessageRoutes().RouteTarget<OrderPlaced>(_ => undeclared)], [], [], _ => { });

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            bus.Publish([new OrderPlaced("order-1")], Ct));

        exception.Message.ShouldContain(undeclared);
        KafkaTestTopics.NamesContaining(kafka.BootstrapServers, undeclared).ShouldBeEmpty();
    }

    [Fact]
    public async Task NewConsumerGroupReadsFromTheEarliestOffset()
    {
        var bus = await OrdersBus(_ => { });
        await Publish(bus, new OrderPlaced("order-1"));
        var late = $"late-{Id}";

        await NewBus(
            [OrdersRoutes()],
            [new MessageChannel(Orders)],
            [new Listener(late, Orders)],
            services => services.AddMessageHandler<OrderPlaced>(Messages.Catch));

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task ARecordWhoseKeyDoesNotMatchTheConsumerGroupsKeysReachesNoHandler()
    {
        var responses = $"payments-responses-{Id}";
        var bus = await NewBus(
            [new MessageRoutes().Route<OrderPlaced>(message => new RoutingTarget(responses, message.Id))],
            [new MessageChannel(responses)],
            [new Listener($"orders-payments-responses-{Id}", responses, "ecommerce.order.*")],
            services => services.AddMessageHandler<OrderPlaced>(Messages.Catch));

        await Publish(bus, new OrderPlaced("ecommerce.invoice.7"), new OrderPlaced("ecommerce.order.1"));

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("ecommerce.order.1"));
    }

    [Fact]
    public async Task TwoMessagesAboutOneEntityShareTheRecordKeyAndPartition()
    {
        var bus = await OrdersBus(_ => { });

        await Publish(bus, new OrderPlaced("order-1"), new ConfirmOrder("order-1"));

        var records = KafkaTestTopics.RecordsOf(kafka.BootstrapServers, Orders);
        records.Count.ShouldBe(2);
        records.ShouldAllBe(record => record.Message.Key == Key);
        records.Select(record => record.Partition).Distinct().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task TwoMessagesAboutOnePaymentShareTheRecordKeyAndPartition()
    {
        var requests = $"payments-requests-{Id}";
        var paymentKey = $"ecommerce.payment.{Guid.NewGuid()}";
        var bus = await NewBus(
            [new MessageRoutes().Route<IOrderMessage>(_ => new RoutingTarget(requests, paymentKey))],
            [new MessageChannel(requests)],
            [],
            _ => { });

        await Publish(bus, new ConfirmOrder("order-1"), new OrderCanceled("order-1"));

        var records = KafkaTestTopics.RecordsOf(kafka.BootstrapServers, requests)
            .Where(record => record.Message.Key == paymentKey)
            .ToList();
        records.Count.ShouldBe(2);
        records.Select(record => record.Partition).Distinct().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task PublishWithACancelledTokenFailsWithACancellation()
    {
        var bus = await OrdersBus(_ => { });

        await Should.ThrowAsync<OperationCanceledException>(() =>
            bus.Publish([new OrderPlaced("order-1")], new CancellationToken(true)));
    }

    [Fact]
    public async Task AConsumerGroupReadsItsTopicOnceAnotherModuleCreatesItAfterTheStart()
    {
        var meetings = $"meetings-external-{Id}";
        var search = $"meetings_search-{Id}";
        var readFailures = new TopicReadFailures(meetings);
        var starting = NewBus(
            [],
            [],
            [new Listener(search, meetings)],
            services => services
                .AddSingleton<ILoggerProvider>(readFailures)
                .AddMessageHandler<OrderPlaced>(Messages.Catch));
        await readFailures.Logged.WaitAsync(TimeSpan.FromSeconds(30), Ct);

        var bus = await NewBus(
            [new MessageRoutes().RouteTarget<OrderPlaced>(_ => meetings)],
            [new MessageChannel(meetings)],
            [],
            _ => { });
        await Publish(bus, new OrderPlaced("order-1"));
        await Step(await starting, _ => Task.CompletedTask);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact(Skip = "Ogooreck's Kafka plugin reports a consumer that rejoined its group as an outsider: https://github.com/oskardudycz/Ogooreck/issues/58")]
    public async Task AConsumerGroupGoesOnReadingAfterItFailsToCommit()
    {
        settings["Messaging:Kafka:Consumer:session.timeout.ms"] = "6000";
        settings["Messaging:Kafka:Consumer:max.poll.interval.ms"] = "6000";
        var handled = 0;
        var bus = await OrdersBus(services => services
            .AddMessageHandler<OrderPlaced>(async (message, ct) =>
            {
                if (Interlocked.Increment(ref handled) == 1)
                    await Task.Delay(TimeSpan.FromSeconds(8), ct);
                await Messages.Catch(message, ct);
            }));

        await Publish(bus, new OrderPlaced("order-1"));
        await Publish(bus, new OrderPlaced("order-2"));

        Messages.Published.ShouldContain(new OrderPlaced("order-2"));
    }

    [Fact]
    public async Task AConsumerGroupReadsEveryRecordOfItsTopic()
    {
        var bus = await NewBus(
            [new MessageRoutes().Route<OrderPlaced>(message => new RoutingTarget(Orders, message.Id))],
            [new MessageChannel(Orders)],
            [OrdersListener()],
            services => services.AddMessageHandler<OrderPlaced>(Messages.Catch));
        var placed = Enumerable.Range(1, 12).Select(number => new OrderPlaced($"ecommerce.order.{number}")).ToArray();

        await Publish(bus, placed.Cast<object>().ToArray());

        Messages.Published.ShouldBe(placed, ignoreOrder: true);
    }

    [Fact]
    public async Task AnotherModulesChannelThatExistsIsPublishedToWithoutBeingCreated()
    {
        var payments = $"payments-requests-{Id}";
        await NewBus([], [new MessageChannel(payments)], [], _ => { });
        var bus = await NewBus(
            [new MessageRoutes().RouteTarget<ConfirmOrder>(_ => payments)],
            [MessageChannel.OfAnotherModule(payments)],
            [],
            _ => { });

        await Publish(bus, new ConfirmOrder("order-1"));

        KafkaTestTopics.RecordsOf(kafka.BootstrapServers, payments).Count.ShouldBe(1);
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
        KafkaTestTopics.NamesContaining(kafka.BootstrapServers, payments).ShouldBeEmpty();
    }

    [Fact]
    public async Task AnAppWhoseBrokerIsDownStartsAndItsPublishFailsWithinThePublishTimeout()
    {
        var publishTimeout = TimeSpan.FromSeconds(2);
        var configuration = new ConfigurationBuilder()
            .AddConfiguration(KafkaBus.Configuration(kafka))
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:kafka"] = "localhost:1",
                ["Messaging:Kafka:PublishTimeout"] = publishTimeout.ToString()
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging().AddSingleton(Mapping()).AddSingleton(OrdersRoutes())
            .AddSingleton(new MessageChannel(Orders))
            .AddKafkaMessageBus(configuration)
            .AddMessageBus(configuration);
        var appServices = new AppServices();
        await using var app = BusTestApp<KafkaBus>.Specification(services).Use(appServices);

        await app.Given().When(Action(_ => Task.CompletedTask)).Then([], Ct);

        var bus = appServices.Services.GetRequiredService<IMessageBus>();
        var startedAt = Stopwatch.GetTimestamp();
        var exception = await Should.ThrowAsync<TimeoutException>(() =>
            bus.Publish([new OrderPlaced("order-1")], Ct));
        exception.Message.ShouldContain(Orders);
        Stopwatch.GetElapsedTime(startedAt).ShouldBeLessThan(publishTimeout * 2);
    }

    [Fact]
    public void AKafkaBusSettingSelectsTheKafkaBus()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddKafkaMessageBus(KafkaBus.Configuration(kafka))
            .AddMessageBus(KafkaBus.Configuration(kafka))
            .BuildServiceProvider();

        var bus = provider.GetRequiredService<IMessageBus>();
        bus.ShouldBeOfType<KafkaMessageBus>();
        provider.GetRequiredService<IEventBus>().ShouldBeSameAs(bus);
        provider.GetRequiredService<ICommandBus>().ShouldBeSameAs(bus);
    }

    public override async ValueTask DisposeAsync()
    {
        foreach (var app in apps.Values)
            await app.DisposeAsync();
        await KafkaTestTopics.DeleteContaining(kafka.BootstrapServers, Id);
        await base.DisposeAsync();
    }

    private sealed class TopicReadFailures(string topic): ILoggerProvider, ILogger
    {
        private readonly TaskCompletionSource logged = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Logged => logged.Task;

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error && formatter(state, exception).Contains($"failed to read topic '{topic}'"))
                logged.TrySetResult();
        }

        public void Dispose() { }
    }
}


public class KafkaBus
{
    public static readonly KafkaPlugin<string, byte[]> Plugin = KafkaPlugin.Decorating<string, byte[]>();

    public static void Listen(KafkaConsumerGroups groups, IEnumerable<MessageBusTests.Listener> listeners)
    {
        foreach (var listener in listeners)
            groups.ConsumerGroup(listener.Name, listener.Channel, listener.Pattern);
    }

    public static IConfiguration Configuration(KafkaContainerFixture kafka) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:kafka"] = kafka.BootstrapServers,
                ["Messaging:Bus"] = "kafka",
                ["Messaging:Retry:InitialInterval"] = "00:00:00.010",
                ["Messaging:Kafka:Consumer:fetch.wait.max.ms"] = "10"
            })
            .Build();

    public static async Task<(ApiSpecification<KafkaBus> App, IMessageBus Bus)> Start(
        IServiceCollection services,
        params ISpecificationPlugin[] plugins
    )
    {
        var appServices = new AppServices();
        var app = BusTestApp<KafkaBus>.Specification(services).Use(Plugin).Use(appServices);
        foreach (var plugin in plugins)
            app = app.Use(plugin);
        IMessageBus bus;
        try
        {
            await app.Given().When(Action(_ => Task.CompletedTask)).Then([], TestContext.Current.CancellationToken);
            bus = appServices.Services.GetRequiredService<IMessageBus>();
            await appServices.Services.GetRequiredService<KafkaMessageBus>()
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

    public static async Task SendRaw(KafkaContainerFixture kafka, string topic, string key, string? typeId,
        byte[] body)
    {
        using var producer = new ProducerBuilder<string, byte[]>(
            new ProducerConfig { BootstrapServers = kafka.BootstrapServers }).Build();
        var headers = new Headers();
        if (typeId != null)
            headers.Add(KafkaMessageBus.TypeId, System.Text.Encoding.UTF8.GetBytes(typeId));

        await producer.ProduceAsync(topic, new Message<string, byte[]> { Key = key, Value = body, Headers = headers });
    }
}
