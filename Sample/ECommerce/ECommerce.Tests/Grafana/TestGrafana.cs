using Core.Testing.Fixtures;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Xunit;

namespace ECommerce.Tests.Grafana;

public sealed class TestGrafana: IAsyncLifetime
{
    private const ushort GrafanaPort = 3000;
    private const ushort OtlpHttpPort = 4318;
    private IContainer? container;

    public Uri Url { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var grafanaPort = await DockerCompose.PortAsync(DockerCompose.Project, "otel-lgtm", GrafanaPort, ct);
        var otlpHttpPort = await DockerCompose.PortAsync(DockerCompose.Project, "otel-lgtm", OtlpHttpPort, ct);

        if (grafanaPort == null || otlpHttpPort == null)
        {
            container = Container();
            await container.StartAsync(ct);
            grafanaPort = container.GetMappedPublicPort(GrafanaPort);
            otlpHttpPort = container.GetMappedPublicPort(OtlpHttpPort);
        }

        Url = new Uri($"http://localhost:{grafanaPort}");
        Environment.SetEnvironmentVariable("Grafana__OtlpEndpoint", $"http://localhost:{otlpHttpPort}");
        Environment.SetEnvironmentVariable("Grafana__MetricsExportInterval", "00:00:00.100");
    }

    public async ValueTask DisposeAsync()
    {
        if (container != null)
            await container.DisposeAsync();
    }

    private static IContainer Container()
    {
        var observability = ObservabilityFolder();

        return new ContainerBuilder("grafana/otel-lgtm:0.41.0")
            .WithEnvironment("GF_PLUGINS_PREINSTALL_AUTO_UPDATE", "false")
            .WithEnvironment("PROMETHEUS_EXTRA_ARGS", "--enable-feature=created-timestamp-zero-ingestion")
            .WithResourceMapping(
                FilePath.Of(Path.Combine(observability, "tempo-config.yaml")),
                FilePath.Of("/otel-lgtm/tempo-config.yaml"))
            .WithResourceMapping(
                DirectoryPath.Of(Path.Combine(observability, "dashboards")),
                DirectoryPath.Of("/otel-lgtm/dashboards"))
            .WithResourceMapping(
                FilePath.Of(Path.Combine(observability, "dashboards.yaml")),
                FilePath.Of("/otel-lgtm/grafana/conf/provisioning/dashboards/e-commerce.yaml"))
            .WithResourceMapping(
                FilePath.Of(Path.Combine(observability, "alerting", "ecommerce.yaml")),
                FilePath.Of("/otel-lgtm/grafana/conf/provisioning/alerting/e-commerce.yaml"))
            .WithPortBinding(GrafanaPort, true)
            .WithPortBinding(OtlpHttpPort, true)
            .WithWaitStrategy(Wait.ForUnixContainer()
                .UntilMessageIsLogged("The OpenTelemetry collector and the Grafana LGTM stack are up and running"))
            .Build();
    }

    private static string ObservabilityFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            var observability = Path.Combine(folder.FullName, "docker", "observability");
            if (Directory.Exists(observability))
                return observability;
        }

        throw new DirectoryNotFoundException(
            $"No docker/observability folder above {AppContext.BaseDirectory} with the Grafana dashboards");
    }
}
