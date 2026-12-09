using System.Text;
using Core.Messaging;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using static Ogooreck.API.ApiSpecification;

namespace Core.RabbitMQ.Tests.Messaging;

public class RabbitMQMessageFaultsTests(RabbitMQContainerFixture rabbitMQ): BrokerMessageFaultsTests
{
    private readonly RabbitMQTestBroker broker = new(rabbitMQ);
    private ApiSpecification<RabbitMQBus>? app;
    private string? collector;

    protected override void AddBus(IServiceCollection services, IReadOnlyList<MessageBusTests.Listener> listeners) =>
        services.AddRabbitMQMessageBus(RabbitMQBus.Configuration(rabbitMQ), queues => RabbitMQBus.Listen(queues, listeners))
            .AddMessageBus(RabbitMQBus.Configuration(rabbitMQ));

    protected override async Task<IMessageBus> Start(IServiceCollection services, MessageFaultsPlugin faults)
    {
        (app, var bus) = await RabbitMQBus.Start(services, faults);
        collector = await broker.CollectEverythingPublishedTo(Orders);
        return bus;
    }

    protected override Task Step(Func<CancellationToken, Task> action) =>
        app!.Given().When(Action(step => action(step.CancellationToken))).Then([], Ct);

    protected override async Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> HeadersPublishedTo(
        string channel,
        int count
    )
    {
        IReadOnlyList<IReadOnlyDictionary<string, string>> published = (await broker.ReceiveAll(collector!, count))
            .Select(message =>
            {
                var headers = (message.BasicProperties.Headers ?? new Dictionary<string, object?>())
                    .ToDictionary(
                        header => header.Key,
                        header => header.Value is byte[] bytes ? Encoding.UTF8.GetString(bytes) : $"{header.Value}");
                if (message.BasicProperties.MessageId is { } messageId)
                    headers["messageId"] = messageId;
                return (IReadOnlyDictionary<string, string>)headers;
            })
            .ToList();
        published.Count.ShouldBe(count);

        return published;
    }

    public override async ValueTask DisposeAsync()
    {
        if (app != null)
            await app.DisposeAsync();
        await broker.DeleteContaining(Id);
        await broker.DisposeAsync();
        await base.DisposeAsync();
    }
}
