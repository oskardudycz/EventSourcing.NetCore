using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using Core.Events;
using Core.Messaging;
using Core.OpenTelemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace Core.Testing.Messaging;

public abstract class BrokerMessageBusTests: MessageBusTests
{
    protected const string Key = "ecommerce.order.1";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public record PublishedMessage(
        string? TypeId,
        string? MessageId,
        string? CorrelationId,
        string? CausationId,
        string? Traceparent
    );

    protected abstract Task<IReadOnlyList<PublishedMessage>> PublishedTo(string channel, int count);

    protected abstract Task SendRaw(string? typeId, byte[] body);

    [Fact]
    public async Task ConsumerMapsTheTypeIdToTheClassItNames()
    {
        var bus = await OrdersBus(services => services.Subscribe<OrderPlaced>(Orders, Messages.Catch))
            .ConfigureAwait(false);

        await Step(bus, _ => SendRaw("test.OrderPlaced", Encoding.UTF8.GetBytes("""{"id":"order-1"}""")))
            .ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task APublishedMessageCarriesItsClassNameAsTypeId()
    {
        var referenceId = Guid.NewGuid();
        var bus = await NewBus(
            [
                OrdersRoutes(),
                new MessageRoutes().Route<PaymentAuthorized>(_ =>
                    new RoutingTarget(Orders, $"ecommerce.order.{referenceId}"))
            ],
            [new MessageChannel(Orders)],
            [OrdersQueue()],
            _ => { }
        ).ConfigureAwait(false);

        await Publish(bus, new PaymentAuthorized($"urn:ecommerce:order:{referenceId}", DateTimeOffset.UtcNow))
            .ConfigureAwait(false);

        (await PublishedTo(Orders, 1).ConfigureAwait(false))[0].TypeId
            .ShouldBe("Core.Testing.Messaging.MessageBusTests+PaymentAuthorized");
    }

    [Fact]
    public async Task AnExplicitNameTravelsAndIsReadBack()
    {
        var bus = await OrdersBus(services => services.Subscribe<OrderPlaced>(Orders, Messages.Catch))
            .ConfigureAwait(false);

        await Publish(bus, new OrderPlaced("order-1")).ConfigureAwait(false);

        (await PublishedTo(Orders, 1).ConfigureAwait(false))[0].TypeId.ShouldBe("test.OrderPlaced");
        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task ADateTimeOffsetKeepsItsOffset()
    {
        var ownOrders = $"own-orders-{Id}";
        var referenceId = Guid.NewGuid();
        var authorizedAt = new DateTimeOffset(2024, 5, 1, 10, 15, 30, TimeSpan.FromHours(2));
        var bus = await NewBus(
            [
                new MessageRoutes().Route<PaymentAuthorized>(_ =>
                    new RoutingTarget(Orders, $"ecommerce.order.{referenceId}"))
            ],
            [new MessageChannel(Orders)],
            [new MessageQueue(ownOrders, Orders, "#")],
            services => services.Subscribe<PaymentAuthorized>(ownOrders, Messages.Catch)
        ).ConfigureAwait(false);

        await Publish(bus, new PaymentAuthorized($"urn:ecommerce:order:{referenceId}", authorizedAt))
            .ConfigureAwait(false);

        var received = Messages.Published.ShouldHaveSingleItem().ShouldBeOfType<PaymentAuthorized>();
        received.AuthorizedAt.ShouldBe(authorizedAt);
        received.AuthorizedAt.Offset.ShouldBe(TimeSpan.FromHours(2));
    }

    [Fact]
    public async Task MessageStartingAProcessCarriesAMessageIdAndAGeneratedCorrelationId()
    {
        var bus = await OrdersBus(_ => { }).ConfigureAwait(false);

        await Publish(bus, new OrderPlaced("order-1")).ConfigureAwait(false);

        var message = (await PublishedTo(Orders, 1).ConfigureAwait(false))[0];
        Guid.TryParse(message.MessageId, out _).ShouldBeTrue();
        Guid.TryParse(message.CorrelationId, out _).ShouldBeTrue();
        message.CausationId.ShouldBe(message.CorrelationId);
        message.Traceparent.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task MessagesPublishedAgainWhileHandlingARedeliveredMessageKeepTheirIds()
    {
        var bus = await OrdersBus(_ => { }).ConfigureAwait(false);

        for (var delivery = 0; delivery < 2; delivery++)
            using (MessageContext.Handling("redelivered-message-id", "process-correlation-id"))
                await Publish(bus, new ConfirmOrder("order-1"), new OrderCanceled("order-1")).ConfigureAwait(false);

        var messageIds = (await PublishedTo(Orders, 4).ConfigureAwait(false))
            .Select(message => message.MessageId)
            .ToList();
        messageIds.Count.ShouldBe(4);
        messageIds.ShouldNotContain("redelivered-message-id");
        messageIds[0].ShouldBe(messageIds[2]);
        messageIds[0].ShouldNotBe(messageIds[1]);
        messageIds[1].ShouldBe(messageIds[3]);
    }

    [Fact]
    public async Task MessagePublishedWhileHandlingAnotherCarriesItsCorrelationAndCausationIds()
    {
        var bus = await OrdersBus(_ => { }).ConfigureAwait(false);

        using (MessageContext.Handling("handled-message-id", "process-correlation-id"))
            await Publish(bus, new OrderPlaced("order-1")).ConfigureAwait(false);

        var message = (await PublishedTo(Orders, 1).ConfigureAwait(false))[0];
        message.CorrelationId.ShouldBe("process-correlation-id");
        message.CausationId.ShouldBe("handled-message-id");
        message.MessageId.ShouldNotBe("handled-message-id");
    }

    [Fact]
    public async Task AHandlerGetsTheCustomerIdThatTheMessageWasPublishedFor()
    {
        var received = new ConcurrentQueue<MessageEnvelope<OrderPlaced>>();
        var bus = await OrdersBus(services => services
            .AddSingleton(received)
            .Subscribe<OrderPlaced, OrderPlacedEnvelopeHandler>(Orders)).ConfigureAwait(false);

        using (MessageContext.ForCustomer("customer-1"))
            await Publish(bus, new OrderPlaced("order-1")).ConfigureAwait(false);

        received.ShouldHaveSingleItem().Metadata.CustomerId.ShouldBe("customer-1");
    }

    [Fact]
    public async Task AMessagePublishedWithNoCustomerReachesTheHandlerWithNoCustomerId()
    {
        var received = new ConcurrentQueue<MessageEnvelope<OrderPlaced>>();
        var bus = await OrdersBus(services => services
            .AddSingleton(received)
            .Subscribe<OrderPlaced, OrderPlacedEnvelopeHandler>(Orders)).ConfigureAwait(false);

        await Publish(bus, new OrderPlaced("order-1")).ConfigureAwait(false);

        received.ShouldHaveSingleItem().Metadata.CustomerId.ShouldBeNull();
    }

    [Fact]
    public async Task HandlerRunsInTheTraceOfThePublishedMessageWithAllItsValues()
    {
        var seen = new ConcurrentQueue<string?>();
        var bus = await OrdersBus(services => services.Subscribe<OrderPlaced>(Orders, (_, _) =>
        {
            seen.Enqueue(global::OpenTelemetry.Baggage.Current.GetBaggage(MessageContext.CorrelationId));
            seen.Enqueue(global::OpenTelemetry.Baggage.Current.GetBaggage(MessageContext.CausationId));
            seen.Enqueue(Activity.Current?.TraceId.ToString());
            seen.Enqueue(Activity.Current?.SpanId.ToString());
            return Task.CompletedTask;
        })).ConfigureAwait(false);
        ActivityTraceId? publisherTraceId = null;

        await Step(bus, async ct =>
        {
            using var publisher = ActivitySourceProvider.Instance.StartActivity("publisher");
            publisherTraceId = publisher?.TraceId;
            using var handling = MessageContext.Handling("handled-message-id", "process-correlation-id");
            await bus.Publish([new OrderPlaced("order-1")], ct).ConfigureAwait(false);
        }).ConfigureAwait(false);

        var messageId = (await PublishedTo(Orders, 1).ConfigureAwait(false))[0].MessageId;
        var values = seen.ToList();
        values.Count.ShouldBe(4);
        values.Take(3).ShouldBe(["process-correlation-id", messageId, publisherTraceId.ToString()]);
        FinishedSpans.All.ShouldContain(span =>
            span.DisplayName == "handle OrderPlaced"
            && span.SpanId.ToString() == values[3]
            && span.TraceId.ToString() == values[2]);
    }

    [Fact]
    public async Task AMessageWithoutATypeIdDoesNotStopTheNextMessageFromBeingHandled()
    {
        var bus = await OrdersBus(services => services.Subscribe<OrderPlaced>(Orders, Messages.Catch))
            .ConfigureAwait(false);

        await Step(bus, async ct =>
        {
            await SendRaw(null, "{}"u8.ToArray()).ConfigureAwait(false);
            await bus.Publish([new OrderPlaced("order-1")], ct).ConfigureAwait(false);
        }).ConfigureAwait(false);

        Messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task StoppingWhileAConsumerIsHandlingAMessageReturnsAtOnceAndFinishesWhenTheConsumerHasFinished()
    {
        var handling = new TaskCompletionSource();
        using var release = new SemaphoreSlim(0);
        var bus = await OrdersBus(services => services.Subscribe<OrderPlaced>(Orders, async (_, _) =>
        {
            handling.TrySetResult();
            await release.WaitAsync().ConfigureAwait(false);
        })).ConfigureAwait(false);
        await bus.Publish([new OrderPlaced("order-1")], CancellationToken.None).ConfigureAwait(false);
        await handling.Task.WaitAsync(Timeout).ConfigureAwait(false);

        var stopped = ((IHostedService)bus).StopAsync(CancellationToken.None);

        stopped.IsCompleted.ShouldBeFalse();
        release.Release();
        await stopped.WaitAsync(Timeout).ConfigureAwait(false);
    }
}
