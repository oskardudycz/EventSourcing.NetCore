using System.Collections.Concurrent;
using System.Diagnostics;
using Core.Events;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Core.Testing.Messaging;

public abstract class MessageBusTests: IDisposable
{
    private const string Key = "ecommerce.order.1";

    protected readonly string Id = Guid.NewGuid().ToString("N")[..8];
    protected readonly string Orders;
    protected readonly MessageCatcher Messages = new();
    protected readonly FinishedSpans FinishedSpans = new();
    private readonly List<ServiceProvider> providers = [];

    protected MessageBusTests() =>
        Orders = $"orders-{Id}";

    protected abstract void AddBus(IServiceCollection services);

    protected MessageRoutes OrdersRoutes() =>
        new MessageRoutes()
            .RouteTarget(MessageRoutes.InNamespace(typeof(MessageBusTests).Namespace!), Orders)
            .RouteKey<IOrderMessage>(_ => Key);

    protected MessageQueue OrdersQueue() =>
        new(Orders, Orders, "#");

    protected IMessageBus OrdersBus(Action<IServiceCollection> subscribe) =>
        NewBus([OrdersRoutes()], [new MessageChannel(Orders)], [OrdersQueue()], subscribe);

    protected IMessageBus NewBus(
        MessageRoutes[] routes,
        MessageChannel[] channels,
        MessageQueue[] queues,
        Action<IServiceCollection> subscribe
    )
    {
        var services = new ServiceCollection();
        foreach (var route in routes)
            services.AddSingleton(route);
        foreach (var channel in channels)
            services.AddSingleton(channel);
        foreach (var queue in queues)
            services.AddSingleton(queue);
        subscribe(services);
        AddBus(services);

        var provider = services.BuildServiceProvider();
        providers.Add(provider);

        return provider.GetRequiredService<IMessageBus>();
    }

    [Fact]
    public async Task ConsumerOpensAStepSpanNamedAfterTheMessageType()
    {
        var bus = OrdersBus(services => services.Subscribe<OrderPlaced>(Orders, Messages.Catch));

        await bus.Publish([new OrderPlaced("order-1")], CancellationToken.None).ConfigureAwait(false);

        FinishedSpans.All.Select(span => span.DisplayName).ShouldContain("handle OrderPlaced");
    }

    [Fact]
    public async Task TheStepSpanCarriesTheMessageIdAndTheProcessItBelongsTo()
    {
        var handlerSpanIds = new ConcurrentQueue<ActivitySpanId?>();
        var bus = OrdersBus(services => services.Subscribe<OrderPlaced>(Orders, (_, _) =>
        {
            handlerSpanIds.Enqueue(Activity.Current?.SpanId);
            return Task.CompletedTask;
        }));

        await bus.Publish([new OrderPlaced("order-1")], CancellationToken.None).ConfigureAwait(false);

        var span = FinishedSpans.All.Where(span => handlerSpanIds.Contains(span.SpanId)).ShouldHaveSingleItem();
        var messageId = span.GetTagItem("messaging.message.id") as string;
        var correlationId = span.GetTagItem("messaging.message.correlation_id") as string;
        messageId.ShouldNotBeNullOrWhiteSpace();
        correlationId.ShouldNotBeNullOrWhiteSpace();
        correlationId.ShouldNotBe(messageId);
        span.GetTagItem("messaging.message.causation_id").ShouldBe(correlationId);
    }

    [Fact]
    public async Task AQueueRunsInOrderEachHandlerThatCanHandleTheMessage()
    {
        var handled = new ConcurrentQueue<string>();
        Func<object, CancellationToken, Task> Handler(string name) => (message, _) =>
        {
            handled.Enqueue($"{name}: {message.GetType().Name}");
            return Task.CompletedTask;
        };
        var bus = OrdersBus(services => services
            .Subscribe<OrderPlaced>(Orders, Handler("placed orders"))
            .Subscribe<OrderPlaced>(Orders, Handler("all orders"))
            .Subscribe<OrderCanceled>(Orders, Handler("all orders")));

        await bus.Publish([new OrderPlaced("order-1"), new OrderCanceled("order-1")], CancellationToken.None).ConfigureAwait(false);

        handled.ShouldBe(["placed orders: OrderPlaced", "all orders: OrderPlaced", "all orders: OrderCanceled"]);
    }

    [Fact]
    public async Task AHandlerGetsTheMessageWithItsIdAndTheQueueItCameFrom()
    {
        var received = new ConcurrentQueue<MessageEnvelope<OrderPlaced>>();
        var bus = OrdersBus(services => services
            .AddSingleton(received)
            .Subscribe<OrderPlaced, OrderPlacedEnvelopeHandler>(Orders));

        await bus.Publish([new OrderPlaced("order-1")], CancellationToken.None).ConfigureAwait(false);

        var envelope = received.ShouldHaveSingleItem();
        envelope.Message.ShouldBe(new OrderPlaced("order-1"));
        envelope.Metadata.MessageId.ShouldNotBeNullOrWhiteSpace();
        envelope.Metadata.CausationId.ShouldBe(envelope.Metadata.CorrelationId);
        envelope.Metadata.Source.ShouldBe(new MessageSource.InQueue(Orders));
    }

    [Fact]
    public async Task DeliversToAllSubscribersOfTheTypeInRegistrationOrder()
    {
        var bus = OrdersBus(services => services
            .Subscribe<OrderPlaced>(Orders, (message, ct) => Messages.Catch(new Handled("first", message), ct))
            .Subscribe<OrderPlaced>(Orders, (message, ct) => Messages.Catch(new Handled("second", message), ct)));

        await bus.Publish([new OrderPlaced("order-1")], CancellationToken.None).ConfigureAwait(false);

        Messages.ShouldReceiveMessages(
            new Handled("first", new OrderPlaced("order-1")),
            new Handled("second", new OrderPlaced("order-1"))
        );
    }

    [Fact]
    public async Task CommandReachesTheQueueBoundToItsChannelOnce()
    {
        var bus = OrdersBus(services => services
            .Subscribe<ConfirmOrder>(Orders, Messages.Catch)
            .Subscribe<OrderPlaced>(Orders, Messages.Catch));

        await bus.Publish([new ConfirmOrder("order-1"), new OrderPlaced("order-1")], CancellationToken.None).ConfigureAwait(false);

        Messages.ShouldReceiveMessages(new ConfirmOrder("order-1"), new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task MessageWithNoSubscriberInTheQueueIsSkippedAndTheNextOneIsHandled()
    {
        var bus = OrdersBus(services => services.Subscribe<OrderPlaced>(Orders, Messages.Catch));

        await bus.Publish([new ConfirmOrder("order-1"), new OrderPlaced("order-1")], CancellationToken.None).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task DeliversByExactRuntimeTypeNotByAssignability()
    {
        var supertypeSubscriber = new MessageCatcher();
        var bus = OrdersBus(services => services
            .Subscribe<IOrderMessage>(Orders, supertypeSubscriber.Catch)
            .Subscribe<OrderCanceled>(Orders, Messages.Catch));

        await bus.Publish([new OrderPlaced("order-1"), new OrderCanceled("order-1")], CancellationToken.None).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderCanceled("order-1"));
        supertypeSubscriber.ShouldNotReceiveAnyMessage();
    }

    [Fact]
    public async Task EveryQueueBoundToTheChannelGetsTheMessage()
    {
        var ownOrders = $"own-orders-{Id}";
        var billing = $"billing-{Id}";
        var billingMessages = new MessageCatcher();
        var bus = NewBus(
            [OrdersRoutes()],
            [new MessageChannel(Orders)],
            [new MessageQueue(ownOrders, Orders, "#"), new MessageQueue(billing, Orders, "#")],
            services => services
                .Subscribe<OrderPlaced>(ownOrders, Messages.Catch)
                .Subscribe<OrderPlaced>(billing, billingMessages.Catch)
        );

        await bus.Publish([new OrderPlaced("order-1")], CancellationToken.None).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
        billingMessages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task ResponseReachesOnlyTheQueueWhosePatternMatches()
    {
        var responses = $"responses-{Id}";
        var invoices = new MessageCatcher();
        var bus = NewBus(
            [new MessageRoutes().Route<OrderPlaced>(message => new RoutingTarget(responses, message.Id))],
            [new MessageChannel(responses)],
            [
                new MessageQueue($"orders-responses-{Id}", responses, "ecommerce.order.*"),
                new MessageQueue($"invoices-responses-{Id}", responses, "ecommerce.invoice.*")
            ],
            services => services
                .Subscribe<OrderPlaced>($"orders-responses-{Id}", Messages.Catch)
                .Subscribe<OrderPlaced>($"invoices-responses-{Id}", invoices.Catch)
        );

        await bus.Publish(
            [new OrderPlaced("ecommerce.order.1"), new OrderPlaced("ecommerce.invoice.7")],
            CancellationToken.None
        ).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("ecommerce.order.1"));
        invoices.ShouldReceiveSingleMessage(new OrderPlaced("ecommerce.invoice.7"));
    }

    [Fact]
    public async Task AStarMatchesOneWordAndAHashMatchesAnyNumberOfWords()
    {
        var responses = $"responses-{Id}";
        var hash = new MessageCatcher();
        var bus = NewBus(
            [new MessageRoutes().Route<OrderPlaced>(message => new RoutingTarget(responses, message.Id))],
            [new MessageChannel(responses)],
            [
                new MessageQueue($"star-{Id}", responses, "ecommerce.*"),
                new MessageQueue($"hash-{Id}", responses, "ecommerce.#")
            ],
            services => services
                .Subscribe<OrderPlaced>($"star-{Id}", Messages.Catch)
                .Subscribe<OrderPlaced>($"hash-{Id}", hash.Catch)
        );

        await bus.Publish(
            [new OrderPlaced("ecommerce"), new OrderPlaced("ecommerce.order"), new OrderPlaced("ecommerce.order.1")],
            CancellationToken.None
        ).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("ecommerce.order"));
        hash.Published.ShouldBe(
            [new OrderPlaced("ecommerce"), new OrderPlaced("ecommerce.order"), new OrderPlaced("ecommerce.order.1")],
            ignoreOrder: true
        );
    }

    [Fact]
    public async Task AQueueBoundToAnotherChannelGetsNothing()
    {
        var ownOrders = $"own-orders-{Id}";
        var payments = $"payments-{Id}";
        var paymentsMessages = new MessageCatcher();
        var bus = NewBus(
            [
                new MessageRoutes()
                    .RouteTarget<ConfirmOrder>(_ => payments)
                    .RouteTarget<OrderPlaced>(_ => Orders)
            ],
            [new MessageChannel(Orders), new MessageChannel(payments)],
            [new MessageQueue(ownOrders, Orders, "#"), new MessageQueue(payments, payments, "#")],
            services => services
                .Subscribe<OrderPlaced>(ownOrders, Messages.Catch)
                .Subscribe<OrderPlaced>(payments, paymentsMessages.Catch)
                .Subscribe<ConfirmOrder>(payments, paymentsMessages.Catch)
        );

        await bus.Publish([new OrderPlaced("order-1"), new ConfirmOrder("order-1")], CancellationToken.None).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
        paymentsMessages.ShouldReceiveSingleMessage(new ConfirmOrder("order-1"));
    }

    [Fact]
    public async Task PublishingAMessageWithoutARouteFailsNamingItsType()
    {
        var bus = NewBus([], [new MessageChannel(Orders)], [OrdersQueue()], _ => { });

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            bus.Publish([new OrderPlaced("order-1")], CancellationToken.None)).ConfigureAwait(false);

        exception.Message.ShouldContain(typeof(OrderPlaced).FullName!);
    }

    [Fact]
    public async Task PublishingToAChannelThatIsNotDeclaredFailsNamingTheChannel()
    {
        var bus = NewBus([new MessageRoutes().RouteTarget<OrderPlaced>(_ => Orders)], [], [], _ => { });

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            bus.Publish([new OrderPlaced("order-1")], CancellationToken.None)).ConfigureAwait(false);

        exception.Message.ShouldContain(Orders);
    }

    [Fact]
    public async Task RoutesGivenByEachModuleAreAllUsed()
    {
        var ownOrders = $"own-orders-{Id}";
        var commands = $"commands-{Id}";
        var commandMessages = new MessageCatcher();
        var bus = NewBus(
            [
                new MessageRoutes().RouteTarget<OrderPlaced>(_ => Orders),
                new MessageRoutes().RouteTarget<ConfirmOrder>(_ => commands)
            ],
            [new MessageChannel(Orders), new MessageChannel(commands)],
            [new MessageQueue(ownOrders, Orders, "#"), new MessageQueue(commands, commands, "#")],
            services => services
                .Subscribe<OrderPlaced>(ownOrders, Messages.Catch)
                .Subscribe<ConfirmOrder>(commands, commandMessages.Catch)
        );

        await bus.Publish([new OrderPlaced("order-1"), new ConfirmOrder("order-1")], CancellationToken.None).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
        commandMessages.ShouldReceiveSingleMessage(new ConfirmOrder("order-1"));
    }

    public void Dispose()
    {
        foreach (var provider in providers)
            provider.Dispose();
        FinishedSpans.Dispose();
        GC.SuppressFinalize(this);
    }

    public interface IOrderMessage;

    public record ConfirmOrder(string Id): IOrderMessage;

    public record OrderPlaced(string Id): IOrderMessage;

    public record OrderCanceled(string Id): IOrderMessage;

    public record Handled(string By, object Message);

    public class OrderPlacedEnvelopeHandler(ConcurrentQueue<MessageEnvelope<OrderPlaced>> received)
        : IEventHandler<MessageEnvelope<OrderPlaced>>
    {
        public Task Handle(MessageEnvelope<OrderPlaced> envelope, CancellationToken ct)
        {
            received.Enqueue(envelope);
            return Task.CompletedTask;
        }
    }
}
