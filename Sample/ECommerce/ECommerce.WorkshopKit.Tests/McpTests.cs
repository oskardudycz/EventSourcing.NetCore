using ModelContextProtocol.Client;
using Shouldly;
using Xunit;
using static ECommerce.WorkshopKit.Tests.AgentConfigs;

namespace ECommerce.WorkshopKit.Tests;

public sealed class WorkshopServices: IAsyncLifetime
{
    public WorkshopPorts Ports { get; } = WorkshopPorts.Free();

    private DockerCompose compose = null!;

    public async ValueTask InitializeAsync()
    {
        compose = new DockerCompose($"workshop-mcp-tests-{Guid.NewGuid():N}", Ports.Environment());
        await compose.Up(["--profile", "workshop-services"],
            "postgres", "kafka", "rabbitmq", "otel-lgtm", "kafbat-ui", "grafana-mcp", "postgres-agent-role",
            "postgres-mcp", "postgres-mcp-bridge", "kafbat-mcp-bridge", "rabbitmq-mcp");
    }

    public async ValueTask DisposeAsync() =>
        await compose.Down("--profile", "workshop-services");

    public async Task<McpClient> Connected(Agent agent, string server, CancellationToken ct)
    {
        McpClient? client = null;
        await RunningWorkshop.Retrying(
            async () => client = await Connect(ServersOf(agent)[server], Ports, ct),
            TimeSpan.FromMinutes(3));

        if (server == "rabbitmq")
            await Call(client!, "rabbitmq_broker_initialize_connection", new()
            {
                ["broker_hostname"] = "rabbitmq",
                ["port"] = 5672,
                ["use_tls"] = false,
                ["username"] = "guest",
                ["password"] = "guest"
            }, ct);

        return client!;
    }
}

[Trait("Category", "SkipCI")]
[Collection(WorkshopContainers.Name)]
public class McpTests(WorkshopServices services): IClassFixture<WorkshopServices>
{
    private static readonly string[] ShippedServers = ["grafana", "kafbat", "postgres", "rabbitmq"];

    private static readonly Dictionary<string, string> AToolOf = new()
    {
        ["grafana"] = "search_tempo_traces",
        ["kafbat"] = "getTopicMessagesV2",
        ["postgres"] = "execute_sql",
        ["rabbitmq"] = "rabbitmq_broker_get_messages"
    };

    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task EachClientsConfig_ConnectsEveryServer()
    {
        foreach (var agent in Agents)
        {
            string.Join(", ", ServersOf(agent).Keys.Order()).ShouldBe(string.Join(", ", ShippedServers), ConfigFileOf(agent));

            foreach (var server in ShippedServers)
            {
                await using var client = await services.Connected(agent, server, ct);
                (await client.ListToolsAsync(cancellationToken: ct)).Select(tool => tool.Name)
                    .ShouldContain(AToolOf[server], $"tools of {server} through {ConfigFileOf(agent)}");
            }
        }
    }

    [Fact]
    public async Task CodexOpenCodeAndAntigravityConfigs_ReachKafbatMcpThroughTheBridge()
    {
        ServersOf(Agent.ClaudeCode)["kafbat"].Transport.ShouldBe(Transport.Sse);

        foreach (var agent in (Agent[])[Agent.Codex, Agent.OpenCode, Agent.Antigravity])
        {
            var kafbat = ServersOf(agent)["kafbat"];
            kafbat.Transport.ShouldBe(Transport.StreamableHttp);
            kafbat.Url.Port.ShouldBe(8094, "the bridge's port");

            await using var client = await services.Connected(agent, "kafbat", ct);
            (await Call(client, "getClusters", [], ct)).ShouldContain("e-commerce");
        }
    }

    [Fact]
    public async Task WriteThroughAnyShippedServer_IsRefused()
    {
        foreach (var agent in Agents)
        {
            await using var grafana = await services.Connected(agent, "grafana", ct);
            await using var postgres = await services.Connected(agent, "postgres", ct);
            await using var kafbat = await services.Connected(agent, "kafbat", ct);
            await using var rabbitMQ = await services.Connected(agent, "rabbitmq", ct);

            var grafanaTools = (await grafana.ListToolsAsync(cancellationToken: ct)).Select(tool => tool.Name).ToList();
            grafanaTools.ShouldNotContain("update_dashboard");
            grafanaTools.ShouldNotContain("create_incident");
            grafanaTools.ShouldNotContain("create_folder");
            (await Call(postgres, "execute_sql", new() { ["sql"] = "create table agent_notes(note text)" }, ct))
                .ShouldStartWith("Error");
            (await IsError(kafbat, "createTopic", new()
            {
                ["clusterName"] = "e-commerce",
                ["topicCreation"] = new Dictionary<string, object?> { ["name"] = "agent-notes", ["partitions"] = 1 }
            }, ct)).ShouldBeTrue();
            var rabbitMQTools = (await rabbitMQ.ListToolsAsync(cancellationToken: ct)).Select(tool => tool.Name).ToList();
            rabbitMQTools.ShouldNotContain("rabbitmq_broker_delete_queue");
            rabbitMQTools.ShouldNotContain("rabbitmq_broker_purge_queue");
            rabbitMQTools.ShouldNotContain("rabbitmq_broker_enqueue");
        }
    }
}
