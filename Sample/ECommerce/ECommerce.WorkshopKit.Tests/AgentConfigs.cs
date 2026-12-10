using System.Diagnostics;
using System.Text.Json;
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
        OpenCode,
        Antigravity
    }

    public static readonly Agent[] Agents = [Agent.ClaudeCode, Agent.Codex, Agent.OpenCode, Agent.Antigravity];

    public static string ConfigFileOf(Agent agent) =>
        agent switch
        {
            Agent.ClaudeCode => ".mcp.json",
            Agent.Codex => ".codex/config.toml",
            Agent.OpenCode => "opencode.json",
            _ => ".agents/plugins/ecommerce-workshop/mcp_config.json"
        };

    public static IReadOnlyDictionary<string, Server> ServersOf(Agent agent)
    {
        var text = File.ReadAllText(KitFolder.PathOf(ConfigFileOf(agent)));

        return agent switch
        {
            Agent.ClaudeCode => JsonNode.Parse(text)!["mcpServers"]!.AsObject()
                .Where(server => server.Value!["url"] is not null)
                .ToDictionary(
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
            Agent.Codex => ((TomlTable)TomlSerializer.Deserialize<TomlTable>(text)!["mcp_servers"]!)
                .Where(server => ((TomlTable)server.Value).ContainsKey("url"))
                .ToDictionary(
                server => server.Key,
                server => new Server(server.Key, Transport.StreamableHttp, new Uri((string)((TomlTable)server.Value)["url"]))),
            Agent.OpenCode => JsonNode.Parse(text)!["mcp"]!["servers"]!.AsObject()
                .Where(server => server.Value!["url"] is not null)
                .ToDictionary(
                server => server.Key,
                server => new Server(server.Key, Transport.StreamableHttp, new Uri(server.Value!["url"]!.GetValue<string>()))),
            _ => JsonNode.Parse(text)!["mcpServers"]!.AsObject()
                .Where(server => server.Value!["url"] is not null)
                .ToDictionary(
                server => server.Key,
                server => new Server(server.Key, Transport.StreamableHttp, new Uri(server.Value!["url"]!.GetValue<string>())))
        };
    }

    public static string CommandOf(Agent agent, string server)
    {
        var text = File.ReadAllText(KitFolder.PathOf(ConfigFileOf(agent)));

        return agent switch
        {
            Agent.ClaudeCode => CommandLine(
                JsonNode.Parse(text)!["mcpServers"]![server]!["command"]!.GetValue<string>(),
                JsonNode.Parse(text)!["mcpServers"]![server]!["args"]!.AsArray().Select(arg => arg!.GetValue<string>())),
            Agent.Codex => CommandLine(
                (string)ServerTable(text, server)["command"],
                ((TomlArray)ServerTable(text, server)["args"]).Select(arg => (string)arg!)),
            Agent.OpenCode => CommandLine(
                JsonNode.Parse(text)!["mcp"]!["servers"]![server]!["command"]!.AsArray().Select(arg => arg!.GetValue<string>())),
            _ => CommandLine(
                JsonNode.Parse(text)!["mcpServers"]![server]!["command"]!.GetValue<string>(),
                JsonNode.Parse(text)!["mcpServers"]![server]!["args"]!.AsArray().Select(arg => arg!.GetValue<string>()))
        };
    }

    public static bool Denies(Agent agent, string server, string tool) =>
        agent switch
        {
            Agent.ClaudeCode => JsonNode.Parse(File.ReadAllText(KitFolder.PathOf(".claude/settings.json")))!
                ["permissions"]!["deny"]!.AsArray().Any(rule => rule!.GetValue<string>() == $"mcp__{server}__{tool}"),
            Agent.Codex => ServerTable(File.ReadAllText(KitFolder.PathOf(ConfigFileOf(agent))), server)
                .TryGetValue("disabled_tools", out var disabled) && ((TomlArray)disabled).Contains(tool),
            Agent.OpenCode => JsonNode.Parse(File.ReadAllText(KitFolder.PathOf(ConfigFileOf(agent))))!["permissions"]!.AsArray()
                .Any(rule => rule!["action"]!.GetValue<string>() == $"{server}_{tool}" &&
                             rule["effect"]!.GetValue<string>() == "deny"),
            _ => AntigravityHookDenies(server, tool)
        };

    private static bool AntigravityHookDenies(string server, string tool)
    {
        var pluginDirectory = KitFolder.PathOf(".agents/plugins/ecommerce-workshop");
        var hooks = JsonNode.Parse(File.ReadAllText(Path.Combine(pluginDirectory, "hooks.json")))!;
        var command = hooks["workshop-guard"]?["PreToolUse"]?.AsArray()
            .SelectMany(entry => entry?["hooks"]?.AsArray() ?? [])
            .Select(hook => hook?["command"]?.GetValue<string>())
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        if (command is null)
            return false;

        var parts = command.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(parts[0], parts.Length > 1 ? parts[1] : "")
            {
                WorkingDirectory = pluginDirectory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false
            }
        };
        process.Start();
        var payload = JsonSerializer.Serialize(new
        {
            toolCall = new
            {
                name = "call_mcp_tool",
                args = new { ServerName = $"ecommerce-workshop_{server}", ToolName = tool, Arguments = new { } }
            }
        });
        process.StandardInput.Write(payload);
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 && JsonNode.Parse(output)?["decision"]?.GetValue<string>() == "deny";
    }

    private static TomlTable ServerTable(string text, string server) =>
        (TomlTable)((TomlTable)TomlSerializer.Deserialize<TomlTable>(text)!["mcp_servers"]!)[server];

    private static string CommandLine(string command, IEnumerable<string> args) => CommandLine([command, .. args]);

    private static string CommandLine(IEnumerable<string> parts) => string.Join(' ', parts);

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
