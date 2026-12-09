using Core.Messaging;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using static Ogooreck.API.ApiSpecification;

namespace Core.Kafka.Tests.Messaging;

public class KafkaMessageFaultsTests(KafkaContainerFixture kafka): BrokerMessageFaultsTests
{
    private ApiSpecification<KafkaBus>? app;

    protected override void AddBus(IServiceCollection services, IReadOnlyList<MessageBusTests.Listener> listeners) =>
        services.AddKafkaMessageBus(KafkaBus.Configuration(kafka), groups => KafkaBus.Listen(groups, listeners))
            .AddMessageBus(KafkaBus.Configuration(kafka));

    protected override async Task<IMessageBus> Start(IServiceCollection services, MessageFaultsPlugin faults)
    {
        (app, var bus) = await KafkaBus.Start(services, faults);
        return bus;
    }

    protected override Task Step(Func<CancellationToken, Task> action) =>
        app!.Given().When(Action(step => action(step.CancellationToken))).Then([], Ct);

    protected override Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> HeadersPublishedTo(
        string channel,
        int count
    )
    {
        IReadOnlyList<IReadOnlyDictionary<string, string>> published = KafkaTestTopics
            .RecordsOf(kafka.BootstrapServers, channel)
            .Select(record => (IReadOnlyDictionary<string, string>)record.Message.Headers
                .GroupBy(header => header.Key)
                .ToDictionary(header => header.Key, header => KafkaTestTopics.Header(record, header.Key)!))
            .ToList();
        published.Count.ShouldBe(count);

        return Task.FromResult(published);
    }

    public override async ValueTask DisposeAsync()
    {
        if (app != null)
            await app.DisposeAsync();
        await KafkaTestTopics.DeleteContaining(kafka.BootstrapServers, Id);
        await base.DisposeAsync();
    }
}
