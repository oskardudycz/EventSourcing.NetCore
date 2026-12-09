using System.Collections.Concurrent;
using System.Net.Sockets;
using Core.Events;
using Core.Messaging;
using Core.Messaging.Faults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;
using static Core.Messaging.Faults.MessageFaults;
using static Core.Testing.Messaging.MessageBusTests;

namespace Core.Testing.Messaging;

public abstract class MessageFaultsTests: IAsyncLifetime
{
    protected const string Key = "ecommerce.order.1";
    protected static readonly TimeSpan SlowBy = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan AtMost = TimeSpan.FromSeconds(30);

    protected readonly string Id = Guid.NewGuid().ToString("N")[..8];
    protected readonly string Orders;
    protected readonly string Customer = Guid.NewGuid().ToString();
    protected readonly string OtherCustomer = Guid.NewGuid().ToString();
    protected readonly FakeTimeProvider Clock = new();
    protected readonly MessageFaults Faults;
    protected readonly ConcurrentQueue<IMessageEnvelope> Handled = new();

    protected MessageFaultsTests()
    {
        Orders = $"orders-{Id}";
        Faults = new MessageFaults(Clock);
    }

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected FaultyMessageBus Bus { get; private set; } = null!;

    protected abstract void AddBus(IServiceCollection services, IReadOnlyList<Listener> listeners);

    protected abstract Task<IMessageBus> Start(IServiceCollection services, MessageFaultsPlugin faults);

    protected abstract Task Step(Func<CancellationToken, Task> action);

    public async ValueTask InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging()
            .AddSingleton(new MessageMapping().Trust(typeof(MessageBusTests).Namespace!))
            .AddSingleton(new MessageRoutes()
                .RouteTarget(MessageRoutes.InNamespace(typeof(MessageBusTests).Namespace!), Orders)
                .RouteKey<IOrderMessage>(_ => Key))
            .AddSingleton(new MessageChannel(Orders))
            .AddMessageHandler<MessageEnvelope<OrderPlaced>>(Handle)
            .AddMessageHandler<MessageEnvelope<OrderCanceled>>(Handle);
        AddBus(services, [new Listener(Orders, Orders)]);

        Bus = (FaultyMessageBus)await Start(services, new MessageFaultsPlugin(Faults)).ConfigureAwait(false);
    }

    public virtual ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AFaultHitsOnlyTheMessagesOfItsTypeAndItsCustomer()
    {
        Faults.SwitchOn(new DeliverTwice(MessageMatch.Of(typeof(OrderPlaced), Customer)));

        await PublishAs(Customer, new OrderCanceled("order-1")).ConfigureAwait(false);
        await PublishAs(OtherCustomer, new OrderPlaced("order-2")).ConfigureAwait(false);
        await PublishAs(Customer, new OrderPlaced("order-3")).ConfigureAwait(false);

        HandledMessages().ShouldBe(
            [new OrderCanceled("order-1"), new OrderPlaced("order-2"), new OrderPlaced("order-3"), new OrderPlaced("order-3")],
            ignoreOrder: true);
    }

    [Fact]
    public async Task DeliveringTwiceGivesTwoDeliveriesWithOneMessageId()
    {
        Faults.SwitchOn(new DeliverTwice(MessageMatch.Of(typeof(OrderPlaced), Customer)));

        await Step(async ct =>
        {
            using var handling = MessageContext.Handling(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
            using var customer = MessageContext.ForCustomer(Customer);
            await Bus.Publish([new OrderPlaced("order-1")], ct).ConfigureAwait(false);
        }).ConfigureAwait(false);

        Handled.Count.ShouldBe(2);
        Handled.First().Metadata.MessageId.ShouldBe(Handled.Last().Metadata.MessageId);
    }

    [Theory]
    [InlineData(nameof(DeliverTwice))]
    [InlineData(nameof(RemoveTraceContext))]
    public async Task AFaultOnOneMessageOfABatchKeepsEveryMessagesId(string faultName)
    {
        var handledMessageId = Guid.NewGuid().ToString();
        object[] batch = [new OrderPlaced("order-1"), new OrderCanceled("order-1"), new OrderPlaced("order-2")];
        var match = MessageMatch.Of(typeof(OrderCanceled), Customer);
        Fault hitting = faultName == nameof(DeliverTwice) ? new DeliverTwice(match) : new RemoveTraceContext(match);

        Faults.SwitchOn(hitting);
        await PublishWhileHandling(handledMessageId, batch).ConfigureAwait(false);
        var idsWithTheFault = MessageIdsOfHandled();
        Handled.Clear();
        Faults.SwitchOff(hitting);
        await PublishWhileHandling(handledMessageId, batch).ConfigureAwait(false);

        MessageIdsOfHandled().ShouldBe(idsWithTheFault);
        idsWithTheFault.Values.ShouldBeUnique();
    }

    [Fact]
    public async Task ADelayHoldsOnlyTheMatchedMessageUntilTheClockReachesItsTime()
    {
        Faults.SwitchOn(new Delay(MessageMatch.Of(typeof(OrderPlaced), Customer), SlowBy));

        await PublishAs(Customer, new OrderPlaced("delayed")).ConfigureAwait(false);
        await PublishAs(OtherCustomer, new OrderPlaced("on time")).ConfigureAwait(false);

        HandledMessages().ShouldBe([new OrderPlaced("on time")]);

        await ClockMovesBy(SlowBy).ConfigureAwait(false);

        HandledMessages().ShouldBe([new OrderPlaced("on time"), new OrderPlaced("delayed")]);
        Handled.Last().Metadata.CustomerId.ShouldBe(Customer);
    }

    [Fact]
    public async Task FailingEveryPublishForATimeFailsThePublishesUntilTheTimeEnds()
    {
        Faults.SwitchOn(new FailEveryPublish(MessageMatch.EveryMessage(), TimeSpan.FromMinutes(3)));

        var failure = await Should.ThrowAsync<IOException>(() =>
            Bus.Publish([new OrderPlaced("order-1")], Ct)).ConfigureAwait(false);
        failure.InnerException.ShouldBeOfType<SocketException>();

        Clock.Advance(TimeSpan.FromMinutes(3));
        await PublishAs(OtherCustomer, new OrderPlaced("order-2")).ConfigureAwait(false);

        HandledMessages().ShouldBe([new OrderPlaced("order-2")]);
    }

    [Fact]
    public async Task ASlowHandlingHoldsOnlyTheMatchedMessageUntilTheClockReachesItsTime()
    {
        Faults.SwitchOn(new SlowHandling(MessageMatch.Of(typeof(OrderPlaced), Customer), SlowBy));

        await PublishAs(OtherCustomer, new OrderPlaced("not matched")).ConfigureAwait(false);
        var matched = Task.Run(() => PublishAs(Customer, new OrderPlaced("matched")), Ct);
        await Bus.WhenHeldHandlers(1, Ct).WaitAsync(AtMost, Ct).ConfigureAwait(false);

        HandledMessages().ShouldBe([new OrderPlaced("not matched")]);

        await ClockMovesBy(SlowBy).ConfigureAwait(false);
        await matched.ConfigureAwait(false);

        HandledMessages().ShouldBe([new OrderPlaced("not matched"), new OrderPlaced("matched")]);
        Bus.HeldHandlers.ShouldBe(0);
    }

    [Fact]
    public async Task ASlowHandlingSwitchedOffStopsHoldingTheMessages()
    {
        var slow = new SlowHandling(MessageMatch.Of(typeof(OrderPlaced), Customer), SlowBy);
        Faults.SwitchOn(slow);
        Faults.SwitchOff(slow);

        await PublishAs(Customer, new OrderPlaced("free")).ConfigureAwait(false);

        HandledMessages().ShouldBe([new OrderPlaced("free")]);
    }

    [Fact]
    public async Task AFaultSwitchedOffStopsHittingTheMessages()
    {
        var twice = new DeliverTwice(MessageMatch.Of(typeof(OrderPlaced), Customer));
        Faults.SwitchOn(twice);
        Faults.SwitchOff(twice);

        await PublishAs(Customer, new OrderPlaced("order-1")).ConfigureAwait(false);

        HandledMessages().ShouldBe([new OrderPlaced("order-1")]);
    }

    protected Task PublishAs(string customerId, params object[] messages) =>
        Step(async ct =>
        {
            using var customer = MessageContext.ForCustomer(customerId);
            await Bus.Publish(messages, ct).ConfigureAwait(false);
        });

    protected Task ClockMovesBy(TimeSpan duration) =>
        Step(_ =>
        {
            Clock.Advance(duration);
            return Task.CompletedTask;
        });

    protected IReadOnlyList<object> HandledMessages() =>
        Handled.Select(envelope => envelope.Message).ToList();

    private Task PublishWhileHandling(string handledMessageId, object[] messages) =>
        Step(async ct =>
        {
            using var handling = MessageContext.Handling(handledMessageId, Guid.NewGuid().ToString());
            using var customer = MessageContext.ForCustomer(Customer);
            await Bus.Publish(messages, ct).ConfigureAwait(false);
        });

    private Dictionary<object, string> MessageIdsOfHandled() =>
        Handled
            .GroupBy(envelope => envelope.Message)
            .ToDictionary(
                handled => handled.Key,
                handled => string.Join(" and ", handled.Select(envelope => envelope.Metadata.MessageId).Distinct()));

    private Task Handle<TMessage>(MessageEnvelope<TMessage> envelope, CancellationToken ct) where TMessage : notnull
    {
        Handled.Enqueue(envelope);
        return Task.CompletedTask;
    }
}
