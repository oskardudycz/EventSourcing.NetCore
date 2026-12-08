using System.Text;
using System.Text.Json.Nodes;
using Core.Messaging;
using Core.RabbitMQ.Messaging;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static Ogooreck.API.ApiSpecification;
using RecordedMeasurement = Core.Testing.Messaging.RecordedMeasurement;

namespace Core.RabbitMQ.Tests.Messaging;

public class RabbitMQMessageBusFailureTests(RabbitMQContainerFixture rabbitMQ): IAsyncDisposable
{
    public record PaymentReceived(string Id);

    public record RoomInspected(string Room, string Inspector);

    private const string Key = "ecommerce.payment.1";

    private readonly RabbitMQTestBroker broker = new(rabbitMQ);
    private readonly string id = Guid.NewGuid().ToString("N")[..8];
    private readonly MessageCatcher messages = new();
    private readonly RecordedMeasurements measurements = new();
    private readonly List<ApiSpecification<RabbitMQBus>> apps = [];

    private string Payments => $"payments-{id}";
    private string Billing => $"billing-{id}";
    private string Shipping => $"shipping-{id}";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryQueueGetsItsOwnDeadLetterQueueThroughADirectExchangeAndKeepsDeadLettersUntilTheyAreConfirmed()
    {
        await Bus(services => services);

        (await broker.Exchange($"{Billing}-dlx")).GetProperty("type").GetString().ShouldBe("direct");
        (await broker.BindingsOf($"{Billing}-dlq"))
            .ShouldBe([new RabbitMQTestBroker.Binding($"{Billing}-dlx", $"{Billing}-dlq", Billing)]);
        var deadLetters = await broker.Queue($"{Billing}-dlq");
        deadLetters.GetProperty("type").GetString().ShouldBe("quorum");
        deadLetters.GetProperty("durable").GetBoolean().ShouldBeTrue();
        var arguments = (await broker.Queue(Billing)).GetProperty("arguments");
        arguments.GetProperty("x-dead-letter-exchange").GetString().ShouldBe($"{Billing}-dlx");
        arguments.GetProperty("x-dead-letter-routing-key").GetString().ShouldBe(Billing);
        arguments.GetProperty("x-dead-letter-strategy").GetString().ShouldBe("at-least-once");
        arguments.GetProperty("x-overflow").GetString().ShouldBe("reject-publish");
    }

    [Fact]
    public async Task BatchWithAMessageThatHasNoRoutePublishesNothing()
    {
        var (_, bus) = await Bus(services => services);
        var collector = await broker.CollectEverythingPublishedTo(Payments);

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            bus.Publish([new PaymentReceived("payment-1"), new object()], Ct));

        exception.Message.ShouldContain(typeof(object).FullName!);
        (await broker.MessageCount(collector)).ShouldBe(0u);
    }

    [Fact]
    public async Task HandlerFailingOnceSucceedsOnTheSecondAttempt()
    {
        var attempts = 0;
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, (message, ct) =>
            ++attempts == 1
                ? throw new InvalidOperationException("Payment gateway unavailable")
                : messages.Catch(message, ct)));

        await Publish(app, new PaymentReceived("payment-1"));

        messages.ShouldReceiveSingleMessage(new PaymentReceived("payment-1"));
        attempts.ShouldBe(2);
        (await broker.MessageCount($"{Billing}-dlq")).ShouldBe(0u);
        DeadLettered().ShouldBe(0);
    }

    [Fact]
    public async Task AFailingHandlerIsCalledOnceMoreThanTheRetriesThenDeadLettered()
    {
        var attempts = 0;
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, (_, _) =>
        {
            Interlocked.Increment(ref attempts);
            throw new InvalidOperationException("Payment gateway unavailable");
        }));

        await Publish(app, new PaymentReceived("payment-1"));

        (await broker.ReceiveAll($"{Billing}-dlq", 1)).Count.ShouldBe(1);
        attempts.ShouldBe(3);
    }

    [Fact]
    public async Task AlwaysFailingHandlerSendsTheMessageToItsQueuesDeadLetterQueueAfterTheLastRetry()
    {
        var attempts = 0;
        var app = await Bus(services => services
                .Subscribe<PaymentReceived>(Billing, (_, _) =>
                {
                    Interlocked.Increment(ref attempts);
                    throw new InvalidOperationException("Payment gateway unavailable");
                })
                .Subscribe<PaymentReceived>(Shipping, messages.Catch),
            new MessageQueue(Billing, Payments, "#"),
            new MessageQueue(Shipping, Payments, "#"));

        await Publish(app, new PaymentReceived("payment-1"), new PaymentReceived("payment-2"));

        var deadLetters = await broker.ReceiveAll($"{Billing}-dlq", 2);
        messages.ShouldReceiveMessages(new PaymentReceived("payment-1"), new PaymentReceived("payment-2"));
        deadLetters.Count.ShouldBe(2);
        attempts.ShouldBe(6);
        (await broker.MessageCount($"{Shipping}-dlq")).ShouldBe(0u);
        DeadLettered().ShouldBe(2);
    }

    [Fact]
    public async Task BodyThatIsNotJsonGoesToTheDeadLetterQueueWithoutRetriesAndTheNextMessageIsHandled()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, messages.Catch));

        await Step(app, async (bus, ct) =>
        {
            await PublishRaw("test.PaymentReceived", """{"id":""");
            await bus.Publish([new PaymentReceived("payment-1")], ct);
        });

        var deadLetter = (await broker.ReceiveAll($"{Billing}-dlq", 1)).ShouldHaveSingleItem();
        messages.ShouldReceiveSingleMessage(new PaymentReceived("payment-1"));
        Encoding.UTF8.GetString(deadLetter.Body.Span).ShouldBe("""{"id":""");
        DeadLettered().ShouldBe(1);
    }

    [Fact]
    public async Task TypeOutsideTheTrustedNamespacesIsNotCreatedAndIsDeadLettered()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, messages.Catch));

        await Step(app, async (bus, ct) =>
        {
            await PublishRaw("System.Diagnostics.Process", "{}");
            await bus.Publish([new PaymentReceived("payment-1")], ct);
        });

        var deadLetter = (await broker.ReceiveAll($"{Billing}-dlq", 1)).ShouldHaveSingleItem();
        messages.ShouldReceiveSingleMessage(new PaymentReceived("payment-1"));
        RabbitMQTestBroker.Header(deadLetter, RabbitMQMessageBus.TypeId).ShouldBe("System.Diagnostics.Process");
    }

    [Fact]
    public async Task TypeNameInsideTheTrustedNamespaceThatNamesNoClassIsDeadLettered()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, messages.Catch));

        await Step(app, (_, _) => PublishRaw($"{typeof(PaymentReceived).Namespace}.NoSuchMessage", "{}"));

        (await broker.ReceiveAll($"{Billing}-dlq", 1)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task MessageWithoutATypeHeaderIsDeadLettered()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, messages.Catch));

        await Step(app, async (bus, ct) =>
        {
            await broker.Send(Payments, Key, null, "{}"u8.ToArray());
            await bus.Publish([new PaymentReceived("payment-1")], ct);
        });

        (await broker.ReceiveAll($"{Billing}-dlq", 1)).Count.ShouldBe(1);
        messages.ShouldReceiveSingleMessage(new PaymentReceived("payment-1"));
    }

    [Fact]
    public async Task ASystemCollectionsTypeIsDeadLetteredInsteadOfRead()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, messages.Catch));

        await Step(app, async (bus, ct) =>
        {
            await PublishRaw("System.Collections.ArrayList", "[]");
            await bus.Publish([new PaymentReceived("payment-1")], ct);
        });

        (await broker.ReceiveAll($"{Billing}-dlq", 1)).Count.ShouldBe(1);
        messages.ShouldReceiveSingleMessage(new PaymentReceived("payment-1"));
    }

    [Fact]
    public async Task DeadLetterCountIsTaggedWithTheStableTypeNameAndTheQueue()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, (_, _) =>
            throw new InvalidOperationException("Payment gateway unavailable")));

        await Publish(app, new PaymentReceived("payment-1"));

        await broker.ReceiveAll($"{Billing}-dlq", 1);
        var count = DeadLetterCounts().ShouldHaveSingleItem();
        count.Tags["message.type"].ShouldBe("test.PaymentReceived");
        count.Value.ShouldBe(1);
    }

    [Fact]
    public async Task DeadLetterCountOfATypeThatIsNotRegisteredIsTaggedUnknown()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, messages.Catch));

        await Step(app, async (_, _) =>
        {
            await PublishRaw($"{typeof(PaymentReceived).Namespace}.NoSuchMessage", "{}");
            await PublishRaw("System.Diagnostics.Process", "{}");
        });

        await broker.ReceiveAll($"{Billing}-dlq", 2);
        DeadLetterCounts().Select(count => count.Tags["message.type"]).Distinct()
            .ShouldBe([UnreadableMessageException.UnknownType]);
        DeadLettered().ShouldBe(2);
    }

    [Fact]
    public async Task OldVersionOfAMessageIsTransformedToTheCurrentOne()
    {
        var app = await Bus(services => services.Subscribe<RoomInspected>(Billing, messages.Catch));

        await Step(app, async (_, _) =>
        {
            await PublishRaw("test.RoomInspected.v1", "\"101\"");
            await PublishRaw("test.RoomInspected.v0", """{"r":"102"}""");
            await PublishRaw("test.RoomInspected", """{"room":"103","inspector":"anna"}""");
        });

        messages.Published.ShouldBe(
            [new RoomInspected("101", "unknown"), new RoomInspected("102", "unknown"), new RoomInspected("103", "anna")],
            ignoreOrder: true);
        (await broker.MessageCount($"{Billing}-dlq")).ShouldBe(0u);
    }

    private async Task<(ApiSpecification<RabbitMQBus> App, IMessageBus Bus)> Bus(
        Func<IServiceCollection, IServiceCollection> subscribe,
        params MessageQueue[] queues
    )
    {
        var services = new ServiceCollection();
        services
            .AddLogging()
            .AddSingleton(Mapping())
            .AddSingleton(new MessageRoutes()
                .RouteTarget(MessageRoutes.InNamespace(typeof(PaymentReceived).Namespace!), Payments)
                .RouteKey<PaymentReceived>(_ => Key)
                .RouteKey<RoomInspected>(_ => Key))
            .AddSingleton(new MessageChannel(Payments));
        foreach (var queue in queues.Length > 0 ? queues : [new MessageQueue(Billing, Payments, "#")])
            services.AddSingleton(queue);
        subscribe(services);
        services.AddRabbitMQMessageBus(RabbitMQBus.Configuration(rabbitMQ))
            .AddMessageBus(RabbitMQBus.Configuration(rabbitMQ));

        var started = await RabbitMQBus.Start(services);
        apps.Add(started.App);
        return started;
    }

    private static MessageMapping Mapping() =>
        new MessageMapping()
            .Trust(typeof(PaymentReceived).Namespace!)
            .Register<PaymentReceived>("test.PaymentReceived")
            .Register<RoomInspected>("test.RoomInspected")
            .Register<string, RoomInspected>("test.RoomInspected.v1", room => new RoomInspected(room, "unknown"))
            .Register("test.RoomInspected.v0",
                (JsonNode json) => new RoomInspected(json["r"]!.GetValue<string>(), "unknown"));

    private static Task Publish((ApiSpecification<RabbitMQBus> App, IMessageBus Bus) app, params object[] published) =>
        Step(app, (bus, ct) => bus.Publish(published, ct));

    private static Task Step(
        (ApiSpecification<RabbitMQBus> App, IMessageBus Bus) app,
        Func<IMessageBus, CancellationToken, Task> action
    ) =>
        app.App.Given().When(Action(step => action(app.Bus, step.CancellationToken))).Then([], Ct);

    private Task PublishRaw(string typeName, string body) =>
        broker.Send(Payments, Key, typeName, Encoding.UTF8.GetBytes(body));

    private IReadOnlyList<RecordedMeasurement> DeadLetterCounts() =>
        measurements.Of(RabbitMQMessageBus.DeadLettered)
            .Where(count => Equals(count.Tags["messaging.destination.name"], Billing))
            .ToList();

    private double DeadLettered() =>
        DeadLetterCounts().Sum(count => count.Value);

    public async ValueTask DisposeAsync()
    {
        foreach (var app in apps)
            await app.DisposeAsync();
        await broker.DeleteContaining(id);
        await broker.DisposeAsync();
        measurements.Dispose();
        GC.SuppressFinalize(this);
    }
}
