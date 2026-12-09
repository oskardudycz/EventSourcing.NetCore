using Core.OpenTelemetry;
using ECommerce.ServiceDefaults;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

public static class Extensions
{
    public static IHostApplicationBuilder AddServiceDefaults(
        this IHostApplicationBuilder builder,
        OpenTelemetryOptions? options = null
    )
    {
        builder.AddECommerceTelemetry(options);

        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            // Turn on resilience by default
            http.AddStandardResilienceHandler();

            // Turn on service discovery by default
            http.AddServiceDiscovery();
        });

        return builder;
    }

    public static IHostApplicationBuilder AddECommerceTelemetry(
        this IHostApplicationBuilder builder,
        OpenTelemetryOptions? options = null
    )
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry(builder.Environment.ApplicationName, options ?? OpenTelemetryOptions.Default);

        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource =>
            {
                if (string.IsNullOrWhiteSpace(builder.Configuration["OTEL_SERVICE_NAME"]))
                    resource.AddService(builder.Environment.ApplicationName);
            })
            .WithTracing(tracing => tracing
                .AddSource(ActivitySourceProvider.DefaultSourceName)
                .AddProcessor(new BaggageSpanTags()))
            .WithMetrics(metrics => metrics.AddMeter(ActivitySourceProvider.DefaultSourceName))
            .WithLogging(logging => logging.AddProcessor(new BaggageLogAttributes()));

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            telemetry
                .WithTracing(tracing => tracing.AddOtlpExporter())
                .WithMetrics(metrics => metrics.AddOtlpExporter())
                .WithLogging(logging => logging.AddOtlpExporter());

        if (builder.Configuration["Grafana:OtlpEndpoint"] is { Length: > 0 } grafana)
        {
            var exportInterval = builder.Configuration.GetValue("Grafana:MetricsExportInterval", TimeSpan.FromSeconds(5));

            telemetry
                .WithTracing(tracing => tracing.AddOtlpExporter("grafana-traces", exporter =>
                    ExportingTo(exporter, grafana, "v1/traces")))
                .WithMetrics(metrics => metrics.AddOtlpExporter("grafana-metrics", (exporter, reader) =>
                {
                    ExportingTo(exporter, grafana, "v1/metrics");
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds =
                        (int)exportInterval.TotalMilliseconds;
                }))
                .WithLogging(logging => logging.AddOtlpExporter("grafana-logs", exporter =>
                    ExportingTo(exporter, grafana, "v1/logs")));
        }

        return builder;
    }

    private static void ExportingTo(OtlpExporterOptions exporter, string endpoint, string signalPath)
    {
        exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
        exporter.Endpoint = new Uri(new Uri(endpoint.TrimEnd('/') + "/"), signalPath);
        exporter.HttpClientFactory = () => new HttpClient();
    }

    public static IHostApplicationBuilder AddDefaultHealthChecks(this IHostApplicationBuilder builder)
    {
        builder.Services.AddHealthChecks()
            // Add a default liveness check to ensure app is responsive
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"])
            .AddCheck<AppStartedHealthCheck>("started");

        return builder;
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        // Uncomment the following line to enable the Prometheus endpoint (requires the OpenTelemetry.Exporter.Prometheus.AspNetCore package)
        // app.MapPrometheusScrapingEndpoint();

        // Adding health checks endpoints to applications in non-development environments has security implications.
        // See https://aka.ms/dotnet/aspire/healthchecks for details before enabling these endpoints in non-development environments.
        if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Workshop"))
        {
            // All health checks must pass for app to be considered ready to accept traffic after starting
            app.MapHealthChecks("/healthz/ready");

            // Only health checks tagged with the "live" tag must pass for app to be considered alive
            app.MapHealthChecks("/healthz/live", new HealthCheckOptions { Predicate = r => r.Tags.Contains("live") });
        }

        return app;
    }
}
