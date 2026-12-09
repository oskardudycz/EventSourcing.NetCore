using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Tomlyn;
using Tomlyn.Model;

namespace ECommerce.WorkshopKit.Tests;

public static class AgentConfigs
{
    public enum Transport
    {
        Sse,
        StreamableHttp
    }

    public record Server(string Name, Transport Transport, Uri Url);

    public enum Agent
    {
        ClaudeCode,
        Codex,
        OpenCode
    }

    public static readonly Agent[] Agents = [Agent.ClaudeCode, Agent.Codex, Agent.OpenCode];

    public static string ConfigFileOf(Agent agent) =>
        agent switch
        {
            Agent.ClaudeCode => ".mcp.json",
            Agent.Codex => ".codex/config.toml",
            _ => "opencode.json"
        };

    public static IReadOnlyDictionary<string, Server> ServersOf(Agent agent)
    {
        var text = File.ReadAllText(KitFolder.PathOf(ConfigFileOf(agent)));

        return agent switch
        {
            Agent.ClaudeCode => JsonNode.Parse(text)!["mcpServers"]!.AsObject().ToDictionary(
                server => server.Key,
                server => new Server(
                    server.Key,
                    server.Value!["type"]!.GetValue<string>() switch
                    {
                        "sse" => Transport.Sse,
                        "http" => Transport.StreamableHttp,
                        var unknown => throw new InvalidOperationException($"Unknown transport {unknown} of {server.Key}")
                    },
                    new Uri(server.Value["url"]!.GetValue<string>()))),
            Agent.Codex => ((TomlTable)TomlSerializer.Deserialize<TomlTable>(text)!["mcp_servers"]!).ToDictionary(
                server => server.Key,
                server => new Server(server.Key, Transport.StreamableHttp, new Uri((string)((TomlTable)server.Value)["url"]))),
            _ => JsonNode.Parse(text)!["mcp"]!["servers"]!.AsObject().ToDictionary(
                server => server.Key,
                server => new Server(server.Key, Transport.StreamableHttp, new Uri(server.Value!["url"]!.GetValue<string>())))
        };
    }

    public static async Task<McpClient> Connect(Server server, WorkshopPorts ports, CancellationToken ct)
    {
        var url = new UriBuilder(server.Url) { Port = ports.ByShippedPort(server.Url.Port) }.Uri;
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = url,
            TransportMode = server.Transport == Transport.Sse ? HttpTransportMode.Sse : HttpTransportMode.StreamableHttp,
            ConnectionTimeout = TimeSpan.FromSeconds(20)
        });

        return await McpClient.CreateAsync(
            transport,
            new McpClientOptions { ClientInfo = new Implementation { Name = "workshop-tests", Version = "1.0.0" } },
            cancellationToken: ct);
    }

    public static async Task<string> Call(McpClient client, string tool, Dictionary<string, object?> arguments, CancellationToken ct)
    {
        var result = await client.CallToolAsync(tool, arguments, cancellationToken: ct);

        return string.Join("\n", result.Content.OfType<TextContentBlock>().Select(text => text.Text));
    }

    public static async Task<bool> IsError(McpClient client, string tool, Dictionary<string, object?> arguments, CancellationToken ct) =>
        (await client.CallToolAsync(tool, arguments, cancellationToken: ct)).IsError is true;
}
