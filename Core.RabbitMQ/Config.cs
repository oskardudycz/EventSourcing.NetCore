using Core.Messaging;
using Core.RabbitMQ.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RabbitMQ.Client;

namespace Core.RabbitMQ;

public static class Config
{
    public static IServiceCollection AddRabbitMQMessageBus(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<RabbitMQQueues>? listen = null
    ) =>
        services.AddMessageTransport<RabbitMQMessageBus>("rabbitmq", transport =>
        {
            var queues = new RabbitMQQueues();
            listen?.Invoke(queues);

            transport.TryAddSingleton(sp => new MessageTypeMapper(sp.GetServices<MessageMapping>()));
            transport.TryAddSingleton(sp => new MessageSerializer(sp.GetRequiredService<MessageTypeMapper>()));
            transport
                .AddSingleton(RabbitMQMessageBusOptions.From(configuration))
                .AddSingleton(queues)
                .AddSingleton<RabbitMQConnection>()
                .AddSingleton<IConnection>(sp => sp.GetRequiredService<RabbitMQConnection>().Connection)
                .AddHostedService(sp => sp.GetRequiredService<RabbitMQMessageBus>());
        });
}
