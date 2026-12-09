using Bielu.AspNetCore.AsyncApi.Extensions;
using Core;
using Core.Configuration;
using Core.Kafka;
using Core.Marten;
using Core.Messaging;
using Core.OpenTelemetry;
using Core.RabbitMQ;
using ECommerce.ServiceDefaults;
using ECommerce.Workshop;
using Marten.Events.Daemon;
using Shipments;

var builder = WebApplication.CreateBuilder(args);

builder.AddECommerceTelemetry(OpenTelemetryOptions.Build(options =>
    options
        .WithTracing(t => t.AddSource("Marten"))
        .WithMetrics(m => m.AddMeter("Marten"))
        .DisableConsoleExporter(true)
));

builder.Services
    .AddNpgsqlDataSource(builder.Configuration.GetRequiredConnectionString("shipments"), dataSource => dataSource.TracingOnlyAppWork())
    .AddECommerceOpenApi(
        "shipments",
        "Shipments",
        "Messages sent to the warehouse as if a module sent them"
    )
    .AddECommerceAsyncApi(
        "shipments",
        "The warehouse. It sets aside products, sends packages through a fulfillment service, puts products back on sale, and answers on shipments-responses.",
        events: ["StockReserved", "PackageWasSent", "ShipmentFailed"]
    )
    .AddCoreServices()
    .AddProblemDetails()
    .AddShipmentsModule(builder.Configuration)
    .AddKafkaMessageBus(builder.Configuration, kafka => kafka
        .ConsumerGroup(ShipmentsMessaging.Requests, topic: ShipmentsMessaging.Requests)
        .ConsumerGroup(ShipmentsMessaging.Internal, topic: ShipmentsMessaging.Internal))
    .AddRabbitMQMessageBus(builder.Configuration, rabbit => rabbit
        .Queue(ShipmentsMessaging.Requests, boundTo: ShipmentsMessaging.Requests)
        .Queue(ShipmentsMessaging.Internal, boundTo: ShipmentsMessaging.Internal))
    .AddMessageBus(builder.Configuration)
    .AddWorkshop(builder.Configuration)
    .AddControllersWithViews();

builder.AddDefaultHealthChecks();
builder.Services
    .AddHealthChecks()
    .AddMartenAsyncDaemonHealthCheck(maxEventLag: 500);

var app = builder.Build();

app.UseExceptionHandler()
    .UseCustomerOfTheRequest()
    .UseStaticFiles()
    .UseRouting()
    .UseAuthorization()
    .UseEndpoints(endpoints =>
    {
        endpoints.MapControllers();
        endpoints.MapWorkshop();
        endpoints.MapMessagePublishing("shipments");
        endpoints.MapOpenApi();
        endpoints.MapAsyncApi();
        endpoints.MapECommerceApiReference(openApiDocument: "shipments", asyncApiDocument: "shipments");
    });

app.MapDefaultEndpoints();

app.Run();

public partial class Program;
