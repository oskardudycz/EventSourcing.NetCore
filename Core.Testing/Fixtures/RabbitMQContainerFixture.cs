using Testcontainers.RabbitMq;
using Xunit;

namespace Core.Testing.Fixtures;

public class RabbitMQContainerFixture: IAsyncLifetime
{
    private const ushort AmqpPort = 5672;
    private const ushort ManagementPort = 15672;

    private readonly string[] connectionStringVariables;
    private RabbitMqContainer? container;

    public RabbitMQContainerFixture() : this([])
    {
    }

    protected RabbitMQContainerFixture(params string[] connectionStringVariables) =>
        this.connectionStringVariables = connectionStringVariables;

    public Uri ConnectionString { get; private set; } = null!;

    public Uri ManagementUrl { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var port = await DockerCompose.PortAsync(DockerCompose.Project, "rabbitmq", AmqpPort).ConfigureAwait(false);
        var managementPort = await DockerCompose.PortAsync(DockerCompose.Project, "rabbitmq", ManagementPort)
            .ConfigureAwait(false);
        if (port != null && managementPort != null)
        {
            ConnectionString = new Uri($"amqp://guest:guest@localhost:{port}");
            ManagementUrl = new Uri($"http://localhost:{managementPort}");
        }
        else
        {
            container = new RabbitMqBuilder("rabbitmq:4.4.0-management")
                .WithPortBinding(ManagementPort, true)
                .Build();
            await container.StartAsync().ConfigureAwait(false);
            ConnectionString = new Uri(container.GetConnectionString());
            ManagementUrl = new Uri($"http://{container.Hostname}:{container.GetMappedPublicPort(ManagementPort)}");
        }

        foreach (var variable in connectionStringVariables)
            Environment.SetEnvironmentVariable(variable, ConnectionString.ToString());
    }

    public async ValueTask DisposeAsync()
    {
        if (container != null)
            await container.DisposeAsync().ConfigureAwait(false);
    }
}
