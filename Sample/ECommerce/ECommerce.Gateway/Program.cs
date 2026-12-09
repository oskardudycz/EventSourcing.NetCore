using Core.OpenTelemetry;

var builder = WebApplication.CreateBuilder(args);

builder
    .AddServiceDefaults(OpenTelemetryOptions.Build(options => options.DisableConsoleExporter(true)))
    .Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.MapReverseProxy();

app.Run();

public partial class Program;
