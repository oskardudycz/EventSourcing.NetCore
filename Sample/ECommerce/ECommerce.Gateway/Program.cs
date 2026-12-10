using Core.OpenTelemetry;

var builder = WebApplication.CreateBuilder(args);

builder
    .AddServiceDefaults(OpenTelemetryOptions.Build(options => options.DisableConsoleExporter(true)))
    .Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.Use((context, next) =>
{
    if (context.Request.Path.Value is "/carts/scalar" or "/orders/scalar" or "/payments/scalar" or "/shipments/scalar")
    {
        context.Response.Redirect(context.Request.Path.Value + "/");
        return Task.CompletedTask;
    }

    return next();
});

app.MapReverseProxy();

app.Run();

public partial class Program;
