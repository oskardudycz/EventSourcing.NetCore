using Bielu.AspNetCore.AsyncApi.Extensions;
using Confluent.Kafka;
using Core;
using Core.Configuration;
using Core.Exceptions;
using Core.Kafka;
using Core.OpenTelemetry;
using Core.Scheduling;
using Core.WebApi.Middlewares.ExceptionHandling;
using Core.WebApi.OptimisticConcurrency;
using ECommerce.ServiceDefaults;
using JasperFx;
using Orders;
using Orders.Api.CustomerOrders;

var builder = WebApplication.CreateBuilder(args);

builder.AddKafkaConsumer<string, string>("kafka", settings =>
{
    settings.Config.GroupId = "Orders";
    settings.Config.AutoOffsetReset = AutoOffsetReset.Earliest;
    settings.Config.EnableAutoCommit = false;
    settings.Config.AllowAutoCreateTopics = true;
});

builder.AddKafkaProducer<string, string>("kafka", settings =>
{
    settings.Config.AllowAutoCreateTopics = true;
});

builder
    .AddServiceDefaults()
    .Services
    .AddNpgsqlDataSource(builder.Configuration.GetRequiredConnectionString("orders"))
    .AddECommerceOpenApi(
        "orders",
        "Orders",
        "The customer's orders: their status, canceling, paying again and the checkout page of a payment"
    )
    .AddECommerceAsyncApi(
        "orders",
        "The customer's order and the process around it. OrderSaga reacts to the checkout, the payment and the shipment, and sends the next command. The order decides when it is confirmed, completed or canceled.",
        events:
        [
            "ShoppingCartCheckedOut", "PaymentAuthorized", "PaymentCaptured", "PaymentFailed", "StockReserved",
            "PackageWasSent", "ShipmentFailed"
        ],
        channelDescriptions: new Dictionary<string, string>
        {
            ["orders-payments-responses"] = "Bound to `payments-responses` with `ecommerce.order.*`.",
            ["orders-shipments-responses"] = "Bound to `shipments-responses` with `ecommerce.order.*`.",
            ["orders-shopping_carts-external"] = "Bound to `shopping_carts-external` with `#`."
        }
    )
    .AddKafkaProducerAndConsumer()
    .AddCoreServices()
    .AddDefaultExceptionHandler(
        (exception, _) => exception switch
        {
            AggregateNotFoundException => exception.MapToProblemDetails(StatusCodes.Status404NotFound),
            ConcurrencyException => exception.MapToProblemDetails(StatusCodes.Status412PreconditionFailed),
            _ => null
        })
    .AddOrdersModule(builder.Configuration)
    .AddOptimisticConcurrencyMiddleware()
    .AddOpenTelemetry("Orders", OpenTelemetryOptions.Build(options =>
        options
            .WithTracing(t => t.AddSource("Marten", "Quartz"))
            .WithMetrics(m => m.AddMeter("Marten", "Quartz"))
            .DisableConsoleExporter(true)
    ))
    .AddQuartzDefaults()
    .AddControllers();

var app = builder.Build();

app.UseExceptionHandler()
    .UseOptimisticConcurrencyMiddleware()
    .UseRouting()
    .UseAuthorization()
    .UseEndpoints(endpoints =>
    {
        endpoints.MapControllers();
        endpoints.MapCustomerOrderEndpoints();
        endpoints.MapOpenApi();
        endpoints.MapAsyncApi();
        endpoints.MapECommerceApiReference(openApiDocument: "orders", asyncApiDocument: "orders");
    });

app.Run();

public partial class Program;
