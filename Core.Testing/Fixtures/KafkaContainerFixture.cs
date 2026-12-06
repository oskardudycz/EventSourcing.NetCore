using Testcontainers.Kafka;
using Xunit;

namespace Core.Testing.Fixtures;

public class KafkaContainerFixture: IAsyncLifetime
{
    private readonly string[] bootstrapServersVariables;
    private KafkaContainer? container;

    public KafkaContainerFixture() : this([])
    {
    }

    protected KafkaContainerFixture(params string[] bootstrapServersVariables) =>
        this.bootstrapServersVariables = bootstrapServersVariables;

    public string BootstrapServers { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var port = await DockerCompose.PortAsync(DockerCompose.Project, "kafka", 9092).ConfigureAwait(false);
        if (port != null)
        {
            BootstrapServers = $"localhost:{port}";
        }
        else
        {
            container = new KafkaBuilder("confluentinc/cp-kafka:8.4.1")
                .WithEnvironment("KAFKA_AUTO_CREATE_TOPICS_ENABLE", "false")
                .WithEnvironment("KAFKA_GROUP_INITIAL_REBALANCE_DELAY_MS", "0")
                .Build();
            await container.StartAsync().ConfigureAwait(false);
            BootstrapServers = container.GetBootstrapAddress();
        }

        foreach (var variable in bootstrapServersVariables)
            Environment.SetEnvironmentVariable(variable, BootstrapServers);
    }

    public async ValueTask DisposeAsync()
    {
        if (container != null)
            await container.DisposeAsync().ConfigureAwait(false);
    }
}
