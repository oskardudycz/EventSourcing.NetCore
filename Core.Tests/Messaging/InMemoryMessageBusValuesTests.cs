using Core.Events;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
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
            .AddSingleton(new MessageQueue("queue", "published", "#"))
            .Subscribe<First>("queue", (_, _) => Observe())
            .Subscribe<Second>("queue", (_, _) => Observe())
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
            "m-1", "m-1", "m-1", null, null, new MessageSource.InStream("Stream-1", 0, 0, DateTimeOffset.UnixEpoch));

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
            "m-1", "c-1", "c-1", null, null, new MessageSource.InStream("Stream-1", 0, 0, DateTimeOffset.UnixEpoch));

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
            null,
            new MessageSource.InStream("Stream-1", 0, 0, DateTimeOffset.UnixEpoch)
        );

        using (MessageContext.Continuing("continue", lastEvent))
            await messageBus.Publish([new First("a")], CancellationToken.None);

        customerIds.ShouldBe(["customer-1"]);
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
