using System.Diagnostics;
using Core.Events;
using Core.Messaging;
using Core.OpenTelemetry;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using Shouldly;
using Xunit;

namespace Core.Tests.Messaging;

public class InMemoryMessageBusValuesTests: IDisposable
{
    public record First(string Id);

    public record Second(string Id);

    private readonly ServiceProvider provider;
    private readonly IMessageBus messageBus;
    private readonly List<string?> messageIds = [];
    private readonly List<string?> correlationIds = [];
    private readonly List<string?> customerIds = [];

    public InMemoryMessageBusValuesTests()
    {
        provider = new ServiceCollection()
            .AddSingleton(new MessageRoutes().RouteTarget(
                MessageRoutes.InNamespace(typeof(InMemoryMessageBusValuesTests).Namespace!), "published"))
            .AddSingleton(new MessageChannel("published"))
            .AddMessageHandler<First>((_, _) => Observe())
            .AddMessageHandler<Second>((_, _) => Observe())
            .AddSingleton<IMessageBus, InMemoryMessageBus>()
            .BuildServiceProvider();
        messageBus = provider.GetRequiredService<IMessageBus>();
    }

    [Fact]
    public async Task MessagesPublishedWithNothingToInheritGetRandomIdsAndNewCorrelationIds()
    {
        await messageBus.Publish([new First("a")], CancellationToken.None);
        await messageBus.Publish([new First("a")], CancellationToken.None);

        messageIds.ShouldBeUnique();
        correlationIds.ShouldBeUnique();
    }

    [Fact]
    public async Task MessagesPublishedWhileHandlingKeepTheCorrelationIdAndGetDerivedIds()
    {
        using (MessageContext.Handling("m-1", "c-1"))
        {
            await messageBus.Publish([new First("a"), new Second("b")], CancellationToken.None);
            await messageBus.Publish([new First("a"), new Second("b")], CancellationToken.None);
        }

        correlationIds.ShouldAllBe(id => id == "c-1");
        messageIds.Count.ShouldBe(4);
        messageIds.ShouldNotContain("m-1");
        messageIds[0].ShouldBe(messageIds[2]);
        messageIds[0].ShouldNotBe(messageIds[1]);
        messageIds[1].ShouldBe(messageIds[3]);
    }

    [Fact]
    public async Task AHandledEventWithoutStoredCorrelationGivesTheSamePublishedIdsOnRedelivery()
    {
        var legacyEvent = new MessageMetadata(
            "m-1", "m-1", "m-1", null, null);

        for (var delivery = 0; delivery < 2; delivery++)
            await MessageContext.Handle(
                "handle First",
                legacyEvent,
                () => messageBus.Publish([new First("a")], CancellationToken.None)
            );

        messageIds.Count.ShouldBe(2);
        messageIds.ShouldNotContain("m-1");
        messageIds[0].ShouldBe(messageIds[1]);
    }

    [Fact]
    public async Task AContinuingScopeWithoutAHandledMessageGivesRandomPublishedIds()
    {
        var lastEvent = new MessageMetadata(
            "m-1", "c-1", "c-1", null, null);

        for (var attempt = 0; attempt < 2; attempt++)
            using (MessageContext.Continuing("continue", lastEvent))
                await messageBus.Publish([new First("a")], CancellationToken.None);

        correlationIds.ShouldAllBe(id => id == "c-1");
        messageIds.Count.ShouldBe(2);
        messageIds.ShouldBeUnique();
    }

    [Fact]
    public async Task AMessagePublishedForACustomerIsHandledForThatCustomerAndOneWithoutForNobody()
    {
        using (MessageContext.ForCustomer("customer-1"))
            await messageBus.Publish([new First("a")], CancellationToken.None);
        await messageBus.Publish([new First("a")], CancellationToken.None);

        customerIds.ShouldBe(["customer-1", null]);
    }

    [Fact]
    public async Task AContinuingScopeTakesTheCustomerIdOfTheLastEvent()
    {
        var lastEvent = new MessageMetadata(
            "m-1",
            "c-1",
            "c-1",
            "customer-1",
            null
        );

        using (MessageContext.Continuing("continue", lastEvent))
            await messageBus.Publish([new First("a")], CancellationToken.None);

        customerIds.ShouldBe(["customer-1"]);
    }

    [Fact]
    public void AContinuingStepIsBelowTheLastEventAndLinksTheWorkItRunsIn()
    {
        using var spans = new FinishedSpans();
        var lastEventSpan = new ActivityContext(
            ActivityTraceId.CreateRandom(), ActivitySpanId.CreateRandom(), ActivityTraceFlags.Recorded);
        var lastEvent = new MessageMetadata("m-1", "c-1", "c-1", null, new PropagationContext(lastEventSpan, default));

        using (var ambient = ActivitySourceProvider.Instance.StartActivity("timer"))
        {
            using (MessageContext.Continuing("continue", lastEvent))
            {
            }

            var step = spans.All.Single(span => span.ParentSpanId == lastEventSpan.SpanId);
            step.TraceId.ShouldBe(lastEventSpan.TraceId);
            step.Links.Select(link => link.Context).ShouldBe([ambient!.Context]);
        }
    }

    private Task Observe()
    {
        messageIds.Add(Baggage.Current.GetBaggage(MessageContext.CausationId));
        correlationIds.Add(Baggage.Current.GetBaggage(MessageContext.CorrelationId));
        customerIds.Add(Baggage.Current.GetBaggage(MessageContext.CustomerId));
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        provider.Dispose();
        GC.SuppressFinalize(this);
    }
}
