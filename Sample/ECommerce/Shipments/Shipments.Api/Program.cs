using Bielu.AspNetCore.AsyncApi.Extensions;
using Core;
using Core.Exceptions;
using Core.Kafka;
using Core.Messaging;
using Core.OpenTelemetry;
using Core.WebApi.Middlewares.ExceptionHandling;
using ECommerce.ServiceDefaults;
using Npgsql;
using OpenTelemetry.Trace;
using Shipments;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddOpenApi()
    .AddECommerceAsyncApi(
        "shipments",
        "The warehouse. It sets aside products, sends packages through a fulfillment service, puts products back on sale, and answers on shipments-responses.",
        events: ["StockReserved", "PackageWasSent", "ShipmentFailed"]
    )
    .AddCoreServices()
    .AddDefaultExceptionHandler(
        (exception, _) => exception switch
        {
            AggregateNotFoundException => exception.MapToProblemDetails(StatusCodes.Status404NotFound),
            // TODO: Add here EF concurrency exception
            // ConcurrencyException => exception.MapToProblemDetails(StatusCodes.Status412PreconditionFailed),
            _ => null
        })
    .AddShipmentsModule(builder.Configuration)
    .AddKafkaMessageBus(builder.Configuration)
    .AddMessageBus(builder.Configuration)
    .AddOpenTelemetry("Shipments", OpenTelemetryOptions.Build(options =>
        options.WithTracing(t =>
            t.AddOtlpExporter()
                .AddNpgsql()
        ).DisableConsoleExporter(true)
    ))
    .AddControllers();
// TODO: Add optimistic concurrency here
// .AddOptimisticConcurrencyMiddleware();

var app = builder.Build();

app.UseExceptionHandler()
    // TODO: Add optimistic concurrency here
    // .UseOptimisticConcurrencyMiddleware()
    .UseRouting()
    .UseAuthorization()
    .UseEndpoints(endpoints =>
    {
        endpoints.MapControllers();
        endpoints.MapAsyncApi();
        endpoints.MapECommerceApiReference(openApiDocument: null, asyncApiDocument: "shipments");
    })
    .ConfigureShipmentsModule();

app.Run();

public partial class Program;
