using Core.Messaging;
using Shouldly;
using Xunit;
using static Core.Testing.Messaging.MessageBusTests;
using static Core.Testing.Messaging.MessageFaults;

namespace Core.Testing.Messaging;

public abstract class BrokerMessageFaultsTests: MessageFaultsTests
{
    private static readonly TimeSpan AtMost = TimeSpan.FromSeconds(30);
    private static readonly string[] TraceContext = ["traceparent", "tracestate"];

    protected abstract Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> HeadersPublishedTo(
        string channel,
        int count
    );

    [Fact]
    public async Task RemovingTheTraceContextKeepsTheMessageIdAndTheCorrelationAndCausationIds()
    {
        Faults.SwitchOn(new RemoveTraceContext(MessageMatch.Of(typeof(OrderPlaced), Customer)));

        await PublishAs(OtherCustomer, new OrderPlaced("order-1")).ConfigureAwait(false);
        await PublishAs(Customer, new OrderPlaced("order-2")).ConfigureAwait(false);

        var headers = await HeadersPublishedTo(Orders, 2).ConfigureAwait(false);
        var normal = headers.Single(message => message[MessageContext.CustomerId] == OtherCustomer);
        var withoutTraceContext = headers.Single(message => message[MessageContext.CustomerId] == Customer);

        normal.Keys.ShouldContain("traceparent");
        withoutTraceContext.Keys.ShouldNotContain("traceparent");
        withoutTraceContext.Keys.ShouldNotContain("tracestate");
        normal.Keys.Except(TraceContext).ShouldBeSubsetOf(withoutTraceContext.Keys);
        withoutTraceContext.Keys.ShouldContain("messageId");
        withoutTraceContext.Keys.ShouldContain(MessageContext.CorrelationId);
        withoutTraceContext.Keys.ShouldContain(MessageContext.CausationId);
        withoutTraceContext["messageId"].ShouldNotBe(normal["messageId"]);
    }

    [Fact]
    public async Task ASlowHandlingHoldsTheMessagesBehindTheMatchedOneInTheQueueUntilTheClockReachesItsTime()
    {
        Faults.SwitchOn(new SlowHandling(MessageMatch.Of(typeof(OrderPlaced), Customer), SlowBy));

        var publishing = Task.Run(() => Step(async ct =>
        {
            using (MessageContext.ForCustomer(Customer))
                await Bus.Publish([new OrderPlaced("matched")], ct).ConfigureAwait(false);
            using (MessageContext.ForCustomer(OtherCustomer))
                await Bus.Publish([new OrderPlaced("behind")], ct).ConfigureAwait(false);
        }), Ct);
        await Bus.WhenHeldHandlers(1, Ct).WaitAsync(AtMost, Ct).ConfigureAwait(false);

        HandledMessages().ShouldBeEmpty();

        await ClockMovesBy(SlowBy).ConfigureAwait(false);
        await publishing.ConfigureAwait(false);

        HandledMessages().ShouldBe([new OrderPlaced("matched"), new OrderPlaced("behind")]);
    }
}
