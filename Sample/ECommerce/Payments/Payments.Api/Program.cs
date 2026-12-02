using Bielu.AspNetCore.AsyncApi.Extensions;
using Core;
using Core.Configuration;
using Core.Exceptions;
using Core.Kafka;
using Core.OpenTelemetry;
using Core.WebApi.Middlewares.ExceptionHandling;
using Core.WebApi.OptimisticConcurrency;
using ECommerce.ServiceDefaults;
using JasperFx;
using Marten.Events.Daemon;
using Payments;

var builder = WebApplication.CreateBuilder(args);

builder.AddKafkaProducer<string, string>("kafka", settings =>
{
    settings.Config.AllowAutoCreateTopics = true;
});

builder.Services
    .AddNpgsqlDataSource(builder.Configuration.GetRequiredConnectionString("payments"))
    .AddOpenApi()
    .AddECommerceAsyncApi(
        "payments",
        "Payments through a payment provider. The customer authorizes a payment on the provider's page. The shop charges the customer later, or cancels the payment. It answers on payments-responses.",
        events: ["PaymentAuthorized", "PaymentCaptured", "PaymentFailed"]
    )
    .AddKafkaProducer()
    .AddCoreServices()
    .AddDefaultExceptionHandler(
        (exception, _) => exception switch
        {
            AggregateNotFoundException => exception.MapToProblemDetails(StatusCodes.Status404NotFound),
            ConcurrencyException => exception.MapToProblemDetails(StatusCodes.Status412PreconditionFailed),
            _ => null
        })
    .AddPaymentsModule(builder.Configuration)
    .AddOptimisticConcurrencyMiddleware()
    .AddOpenTelemetry("Payments", OpenTelemetryOptions.Build(options =>
        options
            .WithTracing(t => t.AddSource("Marten"))
            .WithMetrics(m => m.AddMeter("Marten"))
            .DisableConsoleExporter(true)
    ))
    .AddControllers();

builder.Services
    .AddHealthChecks()
    .AddMartenAsyncDaemonHealthCheck(maxEventLag: 500);

var app = builder.Build();

app.UseExceptionHandler()
    .UseOptimisticConcurrencyMiddleware()
    .UseRouting()
    .UseAuthorization()
    .UseEndpoints(endpoints =>
    {
        endpoints.MapControllers();
        endpoints.MapAsyncApi();
        endpoints.MapECommerceApiReference(openApiDocument: null, asyncApiDocument: "payments");
    });

app.Run();

public partial class Program;
