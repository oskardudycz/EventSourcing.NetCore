using Confluent.Kafka;
using Microsoft.Extensions.Configuration;

namespace Core.Kafka.Messaging;

public record KafkaMessageBusOptions(
    string BootstrapServers,
    TimeSpan PublishTimeout,
    TimeSpan RetryInitialInterval,
    IReadOnlyDictionary<string, string> Consumer
)
{
    public static KafkaMessageBusOptions From(IConfiguration configuration) =>
        new(
            configuration.GetConnectionString("kafka") ?? "localhost:9092",
            configuration.GetValue("Messaging:Kafka:PublishTimeout", TimeSpan.FromSeconds(10)),
            configuration.GetValue("Messaging:Retry:InitialInterval", TimeSpan.FromSeconds(1)),
            configuration.GetSection("Messaging:Kafka:Consumer").GetChildren()
                .ToDictionary(setting => setting.Key, setting => setting.Value!)
        );

    public ProducerConfig ProducerConfig()
    {
        var share = (int)(PublishTimeout * 2 / 5).TotalMilliseconds;

        return new ProducerConfig
        {
            BootstrapServers = BootstrapServers,
            MessageTimeoutMs = share,
            RequestTimeoutMs = share / 2
        };
    }

    public ConsumerConfig ConsumerConfig(string group) =>
        new(new Dictionary<string, string>(Consumer))
        {
            BootstrapServers = BootstrapServers,
            GroupId = group,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        };
}
