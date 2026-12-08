using Microsoft.Extensions.Configuration;

namespace Core.RabbitMQ.Messaging;

public record RabbitMQMessageBusOptions(
    Uri ConnectionString,
    TimeSpan PublishTimeout,
    TimeSpan RetryInitialInterval
)
{
    public static RabbitMQMessageBusOptions From(IConfiguration configuration) =>
        new(
            new Uri(configuration.GetConnectionString("rabbitmq") ?? "amqp://guest:guest@localhost:5672"),
            configuration.GetValue("Messaging:RabbitMQ:PublishTimeout", TimeSpan.FromSeconds(10)),
            configuration.GetValue("Messaging:Retry:InitialInterval", TimeSpan.FromSeconds(1))
        );
}
