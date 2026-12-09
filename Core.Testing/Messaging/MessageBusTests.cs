using System.Collections.Concurrent;
using System.Diagnostics;
using Core.Events;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Core.Testing.Messaging;

public abstract class MessageBusTests: IAsyncDisposable
{
    private const string Key = "ecommerce.order.1";

    protected readonly string Id = Guid.NewGuid().ToString("N")[..8];
    protected readonly string Orders;
    protected readonly MessageCatcher Messages = new();
    protected readonly FinishedSpans FinishedSpans = new();
    private readonly List<ServiceProvider> providers = [];

    protected MessageBusTests() =>
        Orders = $"orders-{Id}";

    protected abstract void AddBus(IServiceCollection services, IReadOnlyList<Listener> listeners);

    protected MessageRoutes OrdersRoutes() =>
        new MessageRoutes()
            .RouteTarget(MessageRoutes.InNamespace(typeof(MessageBusTests).Namespace!), Orders)
            .RouteKey<IOrderMessage>(_ => Key);

    protected Listener OrdersListener() =>
        new(Orders, Orders);

    protected static MessageMapping Mapping() =>
        new MessageMapping()
            .Trust(typeof(MessageBusTests).Namespace!)
            .Register<OrderPlaced>("test.OrderPlaced")
            .Register<ConfirmOrder>("test.ConfirmOrder")
            .Register<OrderCanceled>("test.OrderCanceled");

    protected Task<IMessageBus> OrdersBus(Action<IServiceCollection> subscribe) =>
        NewBus([OrdersRoutes()], [new MessageChannel(Orders)], [OrdersListener()], subscribe);

    protected Task<IMessageBus> NewBus(
        MessageRoutes[] routes,
        MessageChannel[] channels,
        Listener[] listeners,
        Action<IServiceCollection> subscribe
    )
    {
        var services = new ServiceCollection();
        services.AddLogging().AddSingleton(Mapping());
        foreach (var route in routes)
            services.AddSingleton(route);
        foreach (var channel in channels)
            services.AddSingleton(channel);
        subscribe(services);
        AddBus(services, listeners);

        return Build(services);
    }

    protected virtual Task<IMessageBus> Build(ServiceCollection services)
    {
        var provider = services.BuildServiceProvider();
        providers.Add(provider);

        return Task.FromResult(provider.GetRequiredService<IMessageBus>());
    }

    protected virtual Task Step(IMessageBus bus, Func<CancellationToken, Task> action) =>
        action(CancellationToken.None);

    protected Task Publish(IMessageBus bus, params object[] messages) =>
        Step(bus, ct => bus.Publish(messages, ct));

    [Fact]
    public async Task ConsumerOpensAStepSpanNamedAfterTheMessageType()
    {
        var bus = await OrdersBus(services => services.AddMessageHandler<OrderPlaced>(Messages.Catch)).ConfigureAwait(false);

        await Publish(bus, new OrderPlaced("order-1")).ConfigureAwait(false);

        FinishedSpans.All.Select(span => span.DisplayName).ShouldContain("handle OrderPlaced");
    }

    [Fact]
    public async Task TheStepSpanCarriesTheMessageIdAndTheProcessItBelongsTo()
    {
        var handlerSpanIds = new ConcurrentQueue<ActivitySpanId?>();
        var bus = await OrdersBus(services => services.AddMessageHandler<OrderPlaced>((_, _) =>
        {
            handlerSpanIds.Enqueue(Activity.Current?.SpanId);
            return Task.CompletedTask;
        })).ConfigureAwait(false);

        await Publish(bus, new OrderPlaced("order-1")).ConfigureAwait(false);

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
        var bus = await OrdersBus(services => services
            .AddMessageHandler<OrderPlaced>(Handler("placed orders"))
            .AddMessageHandler<OrderPlaced>(Handler("all orders"))
            .AddMessageHandler<OrderCanceled>(Handler("all orders"))).ConfigureAwait(false);

        await Publish(bus, new OrderPlaced("order-1"), new OrderCanceled("order-1")).ConfigureAwait(false);

        handled.ShouldBe(["placed orders: OrderPlaced", "all orders: OrderPlaced", "all orders: OrderCanceled"]);
    }

    [Fact]
    public async Task AHandlerGetsTheMessageWithItsIdAndNoStreamPosition()
    {
        var received = new ConcurrentQueue<MessageEnvelope<OrderPlaced>>();
        var bus = await OrdersBus(services => services
            .AddSingleton(received)
            .AddMessageHandler<MessageEnvelope<OrderPlaced>, OrderPlacedEnvelopeHandler>()).ConfigureAwait(false);

        await Publish(bus, new OrderPlaced("order-1")).ConfigureAwait(false);

        var envelope = received.ShouldHaveSingleItem();
        envelope.Message.ShouldBe(new OrderPlaced("order-1"));
        envelope.Metadata.MessageId.ShouldNotBeNullOrWhiteSpace();
        envelope.Metadata.CausationId.ShouldBe(envelope.Metadata.CorrelationId);
        envelope.Metadata.StreamId.ShouldBeNull();
        envelope.Metadata.StreamPosition.ShouldBeNull();
        envelope.Metadata.LogPosition.ShouldBeNull();
    }

    [Fact]
    public async Task DeliversToAllSubscribersOfTheTypeInRegistrationOrder()
    {
        var bus = await OrdersBus(services => services
            .AddMessageHandler<OrderPlaced>((message, ct) => Messages.Catch(new Handled("first", message), ct))
            .AddMessageHandler<OrderPlaced>((message, ct) => Messages.Catch(new Handled("second", message), ct))).ConfigureAwait(false);

        await Publish(bus, new OrderPlaced("order-1")).ConfigureAwait(false);

        Messages.ShouldReceiveMessages(
            new Handled("first", new OrderPlaced("order-1")),
            new Handled("second", new OrderPlaced("order-1"))
        );
    }

    [Fact]
    public async Task CommandReachesTheQueueBoundToItsChannelOnce()
    {
        var bus = await OrdersBus(services => services
            .AddMessageHandler<ConfirmOrder>(Messages.Catch)
            .AddMessageHandler<OrderPlaced>(Messages.Catch)).ConfigureAwait(false);

        await Publish(bus, new ConfirmOrder("order-1"), new OrderPlaced("order-1")).ConfigureAwait(false);

        Messages.ShouldReceiveMessages(new ConfirmOrder("order-1"), new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task MessageWithNoSubscriberInTheQueueIsSkippedAndTheNextOneIsHandled()
    {
        var bus = await OrdersBus(services => services.AddMessageHandler<OrderPlaced>(Messages.Catch)).ConfigureAwait(false);

        await Publish(bus, new ConfirmOrder("order-1"), new OrderPlaced("order-1")).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task DeliversByExactRuntimeTypeNotByAssignability()
    {
        var supertypeSubscriber = new MessageCatcher();
        var bus = await OrdersBus(services => services
            .AddMessageHandler<IOrderMessage>(supertypeSubscriber.Catch)
            .AddMessageHandler<OrderCanceled>(Messages.Catch)).ConfigureAwait(false);

        await Publish(bus, new OrderPlaced("order-1"), new OrderCanceled("order-1")).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderCanceled("order-1"));
        supertypeSubscriber.ShouldNotReceiveAnyMessage();
    }

    [Fact]
    public async Task PublishingAMessageWithoutARouteFailsNamingItsType()
    {
        var bus = await NewBus([], [new MessageChannel(Orders)], [OrdersListener()], _ => { }).ConfigureAwait(false);

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            bus.Publish([new OrderPlaced("order-1")], CancellationToken.None)).ConfigureAwait(false);

        exception.Message.ShouldContain(typeof(OrderPlaced).FullName!);
    }

    [Fact]
    public async Task PublishingToAChannelThatIsNotDeclaredFailsNamingTheChannel()
    {
        var bus = await NewBus([new MessageRoutes().RouteTarget<OrderPlaced>(_ => Orders)], [], [], _ => { }).ConfigureAwait(false);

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
        var bus = await NewBus(
            [
                new MessageRoutes().RouteTarget<OrderPlaced>(_ => Orders),
                new MessageRoutes().RouteTarget<ConfirmOrder>(_ => commands)
            ],
            [new MessageChannel(Orders), new MessageChannel(commands)],
            [new Listener(ownOrders, Orders), new Listener(commands, commands)],
            services => services
                .AddMessageHandler<OrderPlaced>(Messages.Catch)
                .AddMessageHandler<ConfirmOrder>(commandMessages.Catch)
        ).ConfigureAwait(false);

        await Publish(bus, new OrderPlaced("order-1"), new ConfirmOrder("order-1")).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
        commandMessages.ShouldReceiveSingleMessage(new ConfirmOrder("order-1"));
    }

    public virtual async ValueTask DisposeAsync()
    {
        foreach (var provider in providers)
            await provider.DisposeAsync().ConfigureAwait(false);
        FinishedSpans.Dispose();
        GC.SuppressFinalize(this);
    }

    public record Listener(string Name, string Channel, string Pattern = "#");

    public interface IOrderMessage;

    public record ConfirmOrder(string Id): IOrderMessage;

    public record OrderPlaced(string Id): IOrderMessage;

    public record OrderCanceled(string Id): IOrderMessage;

    public record PaymentAuthorized(string ReferenceId, DateTimeOffset AuthorizedAt);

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
