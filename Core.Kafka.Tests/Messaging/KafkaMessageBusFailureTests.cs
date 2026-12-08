using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using Core.Kafka.Messaging;
using Core.Messaging;
using Core.OpenTelemetry;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static Ogooreck.API.ApiSpecification;
using RecordedMeasurement = Core.Testing.Messaging.RecordedMeasurement;

namespace Core.Kafka.Tests.Messaging;

public class KafkaMessageBusFailureTests(KafkaContainerFixture kafka): IAsyncDisposable
{
    public record PaymentReceived(string Id);

    public record RoomInspected(string Room, string Inspector);

    private const string Key = "ecommerce.payment.1";

    private readonly string id = Guid.NewGuid().ToString("N")[..8];
    private readonly MessageCatcher messages = new();
    private readonly FinishedSpans spans = new();
    private readonly RecordedMeasurements measurements = new();
    private readonly List<ApiSpecification<KafkaBus>> apps = [];

    private string Payments => $"shopping_carts-external-{id}";
    private string Billing => $"orders-shopping_carts-external-{id}";
    private string Shipping => $"shipping-{id}";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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
        DeadLettersOf(Billing).ShouldBeEmpty();
        DeadLettered().ShouldBe(0);
    }

    [Fact]
    public async Task TheHandlingSpanOfAFailedAttemptShowsTheError()
    {
        var attempts = 0;
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, (message, ct) =>
            ++attempts == 1
                ? throw new InvalidOperationException("Payment gateway unavailable")
                : messages.Catch(message, ct)));
        ActivityTraceId? publisherTraceId = null;

        await Step(app, async (bus, ct) =>
        {
            using var publisher = ActivitySourceProvider.Instance.StartActivity("publisher");
            publisherTraceId = publisher?.TraceId;
            await bus.Publish([new PaymentReceived("payment-1")], ct);
        });

        messages.ShouldReceiveSingleMessage(new PaymentReceived("payment-1"));
        var handlings = spans.All
            .Where(span => span.DisplayName == "handle PaymentReceived" && span.TraceId == publisherTraceId)
            .ToList();
        handlings.Count.ShouldBe(2);
        handlings.ShouldContain(span =>
            span.Status == ActivityStatusCode.Error && span.Events.Any(@event => @event.Name == "exception"));
        handlings.ShouldContain(span => span.Status == ActivityStatusCode.Unset);
    }

    [Fact]
    public async Task AlwaysFailingHandlerSendsTheMessageToItsQueuesDeadLetterTopicAfterTheLastRetry()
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

        var deadLetters = DeadLettersOf(Billing);
        deadLetters.Count.ShouldBe(2);
        messages.ShouldReceiveMessages(new PaymentReceived("payment-1"), new PaymentReceived("payment-2"));
        attempts.ShouldBe(6);
        deadLetters.ShouldAllBe(record => DeliveryAttemptOf(record) == 3);
        deadLetters.ShouldAllBe(record => record.Message.Key == Key);
        DeadLettersOf(Shipping).ShouldBeEmpty();
        DeadLettered().ShouldBe(2);
    }

    [Fact]
    public async Task DeadLetterPublishHasASpanInTheTraceOfTheMessage()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, (_, _) =>
            throw new InvalidOperationException("Payment gateway unavailable")));
        ActivityTraceId? publisherTraceId = null;

        await Step(app, async (bus, ct) =>
        {
            using var publisher = ActivitySourceProvider.Instance.StartActivity("publisher");
            publisherTraceId = publisher?.TraceId;
            await bus.Publish([new PaymentReceived("payment-1")], ct);
        });

        DeadLettersOf(Billing).Count.ShouldBe(1);
        spans.All.ShouldContain(span =>
            span.DisplayName.Contains(KafkaMessageBus.DeadLetterTopicOf(Billing)) && span.TraceId == publisherTraceId);
    }

    [Fact]
    public async Task BodyThatIsNotJsonGoesToTheDeadLetterTopicWithoutRetriesAndTheNextMessageIsHandled()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, messages.Catch));

        await Step(app, async (bus, ct) =>
        {
            await PublishRaw("test.PaymentReceived", """{"id":""");
            await bus.Publish([new PaymentReceived("payment-1")], ct);
        });

        var deadLetter = DeadLettersOf(Billing).ShouldHaveSingleItem();
        messages.ShouldReceiveSingleMessage(new PaymentReceived("payment-1"));
        Encoding.UTF8.GetString(deadLetter.Message.Value).ShouldBe("""{"id":""");
        DeliveryAttemptOf(deadLetter).ShouldBe(1);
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

        var deadLetter = DeadLettersOf(Billing).ShouldHaveSingleItem();
        messages.ShouldReceiveSingleMessage(new PaymentReceived("payment-1"));
        KafkaTestTopics.Header(deadLetter, KafkaMessageBus.TypeId).ShouldBe("System.Diagnostics.Process");
        KafkaTestTopics.Header(deadLetter, KafkaMessageBus.ExceptionType)
            .ShouldBe(typeof(UnreadableMessageException).FullName);
        DeliveryAttemptOf(deadLetter).ShouldBe(1);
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

        DeadLettersOf(Billing).Count.ShouldBe(1);
        messages.ShouldReceiveSingleMessage(new PaymentReceived("payment-1"));
    }

    [Fact]
    public async Task DeadLetterCountIsTaggedWithTheStableTypeNameAndTheQueue()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, (_, _) =>
            throw new InvalidOperationException("Payment gateway unavailable")));

        await Publish(app, new PaymentReceived("payment-1"));

        DeadLettersOf(Billing).Count.ShouldBe(1);
        DeadLetterCounts().ShouldHaveSingleItem().Tags["message.type"].ShouldBe("test.PaymentReceived");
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

        DeadLettersOf(Billing).Count.ShouldBe(2);
        DeadLetterCounts().Select(count => count.Tags["message.type"]).Distinct()
            .ShouldBe([UnreadableMessageException.UnknownType]);
        DeadLettered().ShouldBe(2);
    }

    [Fact]
    public async Task BatchWithAMessageThatHasNoRoutePublishesNothing()
    {
        var (_, bus) = await Bus(services => services);

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            bus.Publish([new PaymentReceived("payment-1"), new object()], Ct));

        exception.Message.ShouldContain(typeof(object).FullName!);
        KafkaTestTopics.RecordsOf(kafka.BootstrapServers, Payments).ShouldBeEmpty();
    }

    [Fact]
    public async Task TypeNameInsideTheTrustedNamespaceThatNamesNoClassIsDeadLettered()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, messages.Catch));

        await Step(app, (_, _) => PublishRaw($"{typeof(PaymentReceived).Namespace}.NoSuchMessage", "{}"));

        KafkaTestTopics.Header(DeadLettersOf(Billing).ShouldHaveSingleItem(), KafkaMessageBus.ExceptionType)
            .ShouldBe(typeof(UnreadableMessageException).FullName);
    }

    [Fact]
    public async Task MessageIsNotLostWhenTheFirstDeadLetterPublishFails()
    {
        var app = await Bus(services =>
        {
            services.Subscribe<PaymentReceived>(Billing, (_, _) =>
                throw new InvalidOperationException("Payment gateway unavailable"));
            return services;
        }, failFirstDeadLetter: true);

        await Publish(app, new PaymentReceived("payment-1"));

        DeadLettersOf(Billing).Count.ShouldBe(1);
        DeadLettered().ShouldBe(1);
    }

    [Fact]
    public async Task RecordWithoutATypeHeaderIsDeadLettered()
    {
        var app = await Bus(services => services.Subscribe<PaymentReceived>(Billing, messages.Catch));

        await Step(app, async (bus, ct) =>
        {
            await KafkaBus.SendRaw(kafka, Payments, Key, null, "{}"u8.ToArray());
            await bus.Publish([new PaymentReceived("payment-1")], ct);
        });

        DeadLettersOf(Billing).Count.ShouldBe(1);
        messages.ShouldReceiveSingleMessage(new PaymentReceived("payment-1"));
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
        DeadLettersOf(Billing).ShouldBeEmpty();
    }

    private Task<(ApiSpecification<KafkaBus> App, IMessageBus Bus)> Bus(
        Func<IServiceCollection, IServiceCollection> subscribe,
        params MessageQueue[] queues
    ) =>
        Bus(subscribe, false, queues);

    private async Task<(ApiSpecification<KafkaBus> App, IMessageBus Bus)> Bus(
        Func<IServiceCollection, IServiceCollection> subscribe,
        bool failFirstDeadLetter,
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
        services.AddKafkaMessageBus(KafkaBus.Configuration(kafka)).AddMessageBus(KafkaBus.Configuration(kafka));
        if (failFirstDeadLetter)
            FailingFirstDeadLetter.Decorate(services);

        var started = await KafkaBus.Start(services);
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

    private static Task Publish((ApiSpecification<KafkaBus> App, IMessageBus Bus) app, params object[] published) =>
        Step(app, (bus, ct) => bus.Publish(published, ct));

    private static Task Step(
        (ApiSpecification<KafkaBus> App, IMessageBus Bus) app,
        Func<IMessageBus, CancellationToken, Task> action
    ) =>
        app.App.Given().When(Action(step => action(app.Bus, step.CancellationToken))).Then([], Ct);

    private Task PublishRaw(string typeName, string body) =>
        KafkaBus.SendRaw(kafka, Payments, Key, typeName, Encoding.UTF8.GetBytes(body));

    private IReadOnlyList<ConsumeResult<string, byte[]>> DeadLettersOf(string queue) =>
        KafkaTestTopics.RecordsOf(kafka.BootstrapServers, KafkaMessageBus.DeadLetterTopicOf(queue));

    private IReadOnlyList<RecordedMeasurement> DeadLetterCounts() =>
        measurements.Of(KafkaMessageBus.DeadLettered)
            .Where(count => Equals(count.Tags["messaging.destination.name"], Billing))
            .ToList();

    private double DeadLettered() =>
        DeadLetterCounts().Sum(count => count.Value);

    private static int DeliveryAttemptOf(ConsumeResult<string, byte[]> record) =>
        record.Message.Headers.TryGetLastBytes(KafkaMessageBus.DeliveryAttempt, out var value)
            ? BinaryPrimitives.ReadInt32BigEndian(value)
            : 0;

    public async ValueTask DisposeAsync()
    {
        foreach (var app in apps)
            await app.DisposeAsync();
        await KafkaTestTopics.DeleteContaining(kafka.BootstrapServers, id);
        spans.Dispose();
        measurements.Dispose();
        GC.SuppressFinalize(this);
    }

    public class FailingFirstDeadLetter: DispatchProxy
    {
        private IProducer<string, byte[]> inner = null!;
        private int deadLetters;

        public static void Decorate(IServiceCollection services)
        {
            var index = services.ToList().FindLastIndex(service => service.ServiceType == typeof(IProducer<string, byte[]>));
            var original = services[index];
            services[index] = ServiceDescriptor.Singleton(provider =>
            {
                var proxy = Create<IProducer<string, byte[]>, FailingFirstDeadLetter>();
                ((FailingFirstDeadLetter)(object)proxy).inner =
                    (IProducer<string, byte[]>)original.ImplementationFactory!(provider);
                return proxy;
            });
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name == nameof(IProducer<string, byte[]>.ProduceAsync)
                && args?[0] is string topic && topic.EndsWith("-dlt")
                && Interlocked.Increment(ref deadLetters) == 1)
                return Task.FromException<DeliveryResult<string, byte[]>>(
                    new KafkaException(new Error(ErrorCode.Local_Transport, "The broker is unreachable")));

            try
            {
                return method!.Invoke(inner, args);
            }
            catch (TargetInvocationException exception)
            {
                throw exception.InnerException!;
            }
        }
    }
}
