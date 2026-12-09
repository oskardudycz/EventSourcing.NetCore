using Core.Commands;
using Core.Events;
using Core.Messaging;
using Core.Testing.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

using static Core.Testing.Messaging.MessageBusTests;

namespace Core.Tests.Messaging;

public class MessageBusSettingTests
{
    [Fact]
    public void AMissingBusSettingSelectsKafka()
    {
        var exception = Should.Throw<InvalidOperationException>(() =>
            new ServiceCollection().AddMessageBus(Configuration(null)));

        exception.Message.ShouldBe("Messaging:Bus 'kafka' needs its transport, which the app did not register");
    }

    [Fact]
    public void AnInMemoryBusSettingSelectsTheInMemoryBus()
    {
        using var provider = new ServiceCollection()
            .AddMessageBus(Configuration("in-memory"))
            .BuildServiceProvider();

        var bus = provider.GetRequiredService<IMessageBus>();
        bus.ShouldBeOfType<InMemoryMessageBus>();
        provider.GetRequiredService<IEventBus>().ShouldBeSameAs(bus);
        provider.GetRequiredService<ICommandBus>().ShouldBeSameAs(bus);
    }

    [Fact]
    public void AnUnknownBusSettingFailsTheStartNamingItAndTheAllowedValues()
    {
        var exception = Should.Throw<InvalidOperationException>(() =>
            new ServiceCollection().AddMessageBus(Configuration("carrier-pigeon")));

        exception.Message.ShouldBe(
            "Messaging:Bus 'carrier-pigeon' is not one of the allowed values: in-memory, kafka, rabbitmq");
    }

    [Fact]
    public async Task AnAppWithRoutesOptedOutDeliversByType()
    {
        var messages = new MessageCatcher();
        await using var provider = new ServiceCollection()
            .AddMessageHandler<OrderPlaced>(messages.Catch)
            .AddMessageBus(Configuration("in-memory", routes: "none"))
            .BuildServiceProvider();

        await provider.GetRequiredService<IMessageBus>().Publish([new OrderPlaced("order-1")], CancellationToken.None);

        messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task AnAppWithRoutesOptedOutSendsACommandToItsCommandHandler()
    {
        var messages = new MessageCatcher();
        await using var provider = new ServiceCollection()
            .AddSingleton(messages)
            .AddCommandHandler<ConfirmOrder, CatchingHandler>()
            .AddMessageBus(Configuration("in-memory", routes: "none"))
            .BuildServiceProvider();

        await provider.GetRequiredService<ICommandBus>().Send(new ConfirmOrder("order-1"), CancellationToken.None);

        messages.ShouldReceiveSingleMessage(new ConfirmOrder("order-1"));
    }

    [Fact]
    public async Task AnAppWithRoutesOptedOutPublishesAnEventToItsEventHandlers()
    {
        var messages = new MessageCatcher();
        var envelopes = new MessageCatcher();
        await using var provider = new ServiceCollection()
            .AddSingleton(messages)
            .AddEventHandler<OrderPlaced, CatchingHandler>()
            .AddEventHandler<MessageEnvelope<OrderPlaced>>((envelope, ct) => envelopes.Catch(envelope.Message, ct))
            .AddMessageBus(Configuration("in-memory", routes: "none"))
            .BuildServiceProvider();

        await provider.GetRequiredService<IMessageBus>().Publish([new OrderPlaced("order-1")], CancellationToken.None);

        messages.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
        envelopes.ShouldReceiveSingleMessage(new OrderPlaced("order-1"));
    }

    [Fact]
    public async Task AnAppWithoutTheOptOutFailsOnAMissingRoute()
    {
        var messages = new MessageCatcher();
        await using var provider = new ServiceCollection()
            .AddMessageHandler<OrderPlaced>(messages.Catch)
            .AddMessageBus(Configuration("in-memory"))
            .BuildServiceProvider();

        var exception = await Should.ThrowAsync<InvalidOperationException>(() =>
            provider.GetRequiredService<IMessageBus>().Publish([new OrderPlaced("order-1")], CancellationToken.None));

        exception.Message.ShouldContain(typeof(OrderPlaced).FullName!);
        messages.Published.ShouldBeEmpty();
    }

    [Fact]
    public void RegisteringAHandlerForAMessageItDoesNotHandleFailsNamingBoth()
    {
        var exception = Should.Throw<ArgumentException>(() =>
            new ServiceCollection().AddMessageHandler<OrderCanceled, CatchingHandler>());

        exception.Message.ShouldContain(typeof(CatchingHandler).FullName!);
        exception.Message.ShouldContain(typeof(OrderCanceled).FullName!);
    }

    public class CatchingHandler(MessageCatcher messages): ICommandHandler<ConfirmOrder>, IEventHandler<OrderPlaced>
    {
        public Task Handle(ConfirmOrder command, CancellationToken ct) => messages.Catch(command, ct);

        public Task Handle(OrderPlaced @event, CancellationToken ct) => messages.Catch(@event, ct);
    }

    private static IConfiguration Configuration(string? bus, string? routes = null) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Messaging:Bus"] = bus,
                ["Messaging:InMemory:Routes"] = routes
            })
            .Build();
}
