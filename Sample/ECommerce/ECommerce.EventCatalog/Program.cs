extern alias carts;
extern alias orders;
extern alias payments;
extern alias shipments;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

Directory.SetCurrentDirectory(AppContext.BaseDirectory);

var eventCatalog = Path.GetFullPath(Path.Combine(SourceDirectory(), "..", "eventcatalog"));
var specs = Path.Combine(eventCatalog, "specs");

await WriteDocuments<carts::Program>("openapi/shopping_carts.json", "asyncapi/shopping_carts.json");
await WriteDocuments<orders::Program>("openapi/orders.json", "asyncapi/orders.json");
await WriteDocuments<payments::Program>("openapi/payments.json", "asyncapi/payments.json");
await WriteDocuments<shipments::Program>("asyncapi/shipments.json");

using var generate = Process.Start(new ProcessStartInfo("npm", "run generate") { WorkingDirectory = eventCatalog })!;
await generate.WaitForExitAsync();
return generate.ExitCode;

async Task WriteDocuments<TProgram>(params string[] documents) where TProgram : class
{
    await using var app = new InMemoryApp<TProgram>();
    using var client = app.CreateClient();

    foreach (var document in documents)
    {
        var json = JsonNode.Parse(await client.GetStringAsync(document))!;
        if (json["paths"]?.AsObject().Remove("/messages") == true)
            foreach (var schema in (string[])["PublishedMessage", "JsonElement"])
                json["components"]!["schemas"]!.AsObject().Remove(schema);
        var file = Path.Combine(specs, document.Replace('/', '-'));
        await File.WriteAllTextAsync(file, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Wrote {file}");
    }
}

static string SourceDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

internal sealed class InMemoryApp<TProgram>: WebApplicationFactory<TProgram> where TProgram : class
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder
            .UseSetting("Messaging:Bus", "in-memory")
            .UseSetting("Workers:Scheduled", "false")
            .UseSetting("Logging:LogLevel:Default", "Warning");
}
