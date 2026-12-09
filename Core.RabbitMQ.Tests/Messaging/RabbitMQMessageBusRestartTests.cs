using Core.Messaging;
using Core.Testing.Fixtures;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;
using static Core.Testing.Messaging.MessageBusTests;

namespace Core.RabbitMQ.Tests.Messaging;

public class RabbitMQMessageBusRestartTests(RabbitMQContainerFixture rabbitMQ): IAsyncDisposable
{
    private readonly RabbitMQTestBroker broker = new(rabbitMQ);
    private readonly string id = Guid.NewGuid().ToString("N")[..8];
    private readonly MessageCatcher messages = new();

    private string Orders => $"orders-{id}";

    [Fact]
    public async Task WaitingMessagesAreHandledAfterARestart()
    {
        var (beforeRestart, _) = await RabbitMQBus.Start(Services(true, _ => { }));
        await beforeRestart.DisposeAsync();
        var (publisher, bus) = await RabbitMQBus.Start(Services(false, _ => { }));
        await bus.Publish([new OrderPlaced("order-1"), new OrderPlaced("order-2")], TestContext.Current.CancellationToken);
        await publisher.DisposeAsync();

        (await broker.ExchangeNames()).ShouldContain(Orders);
        (await broker.QueueNames()).ShouldContain(Orders);
        (await broker.BindingsOf(Orders)).ShouldBe([new RabbitMQTestBroker.Binding(Orders, Orders, "#")]);

        var (afterRestart, _) = await RabbitMQBus.Start(Services(true, services =>
            services.AddMessageHandler<OrderPlaced>(messages.Catch)));
        await afterRestart.DisposeAsync();

        messages.Published.ShouldBe([new OrderPlaced("order-1"), new OrderPlaced("order-2")], ignoreOrder: true);
    }

    private ServiceCollection Services(bool listening, Action<IServiceCollection> subscribe)
    {
        var services = new ServiceCollection();
        services
            .AddLogging()
            .AddSingleton(new MessageMapping()
                .Trust(typeof(MessageBusTests).Namespace!)
                .Register<OrderPlaced>("test.OrderPlaced"))
            .AddSingleton(new MessageRoutes()
                .RouteTarget(MessageRoutes.InNamespace(typeof(MessageBusTests).Namespace!), Orders)
                .RouteKey<IOrderMessage>(_ => "ecommerce.order.1"))
            .AddSingleton(new MessageChannel(Orders));
        subscribe(services);
        services.AddRabbitMQMessageBus(RabbitMQBus.Configuration(rabbitMQ), queues =>
            {
                if (listening)
                    queues.Queue(Orders, Orders);
            })
            .AddMessageBus(RabbitMQBus.Configuration(rabbitMQ));

        return services;
    }

    public async ValueTask DisposeAsync()
    {
        await broker.DeleteContaining(id);
        await broker.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
