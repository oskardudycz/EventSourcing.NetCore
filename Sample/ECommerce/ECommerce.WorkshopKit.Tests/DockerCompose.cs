using System.Diagnostics;
using System.Text.Json.Nodes;

namespace ECommerce.WorkshopKit.Tests;

public sealed class DockerCompose(string project, IReadOnlyDictionary<string, string> environment)
{
    public static readonly string File = KitFolder.PathOf("docker", "docker-compose.yml");

    public static async Task<JsonObject> Config(IReadOnlyDictionary<string, string> environment, params string[] arguments)
    {
        var output = await Run(environment, [.. arguments, "config", "--format", "json"]);
        return JsonNode.Parse(output)!.AsObject();
    }

    public Task<string> Up(string[] options, params string[] upArguments) =>
        Run(environment, ["--project-name", project, .. options, "up", "--detach", "--wait", "--wait-timeout", "900", .. upArguments]);

    public Task<string> Logs(string service) =>
        Run(environment, ["--project-name", project, "logs", service]);

    public Task<string> Down(params string[] arguments) =>
        Run(environment, ["--project-name", project, .. arguments, "down", "--volumes", "--remove-orphans"]);

    public static async Task<string> Run(IReadOnlyDictionary<string, string> environment, string[] arguments)
    {
        var start = new ProcessStartInfo("docker")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in (string[])["compose", "--file", File, .. arguments])
            start.ArgumentList.Add(argument);
        start.Environment.Remove("WORKSHOP_SCENARIO");
        start.Environment.Remove("MESSAGING_BUS");
        foreach (var (name, value) in environment)
            start.Environment[name] = value;

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
            throw new InvalidOperationException(
                $"docker compose {string.Join(' ', arguments)} exited with {process.ExitCode}: {await errors}");

        return await output + await errors;
    }
}
