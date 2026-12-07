using Core.Commands;
using Core.Events;
using Core.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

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

    private static IConfiguration Configuration(string? bus) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Messaging:Bus"] = bus })
            .Build();
}
