using Bielu.AspNetCore.AsyncApi.Extensions;
using Carts;
using Carts.Api.CurrentShoppingCarts;
using Core;
using Core.Configuration;
using Core.Exceptions;
using Core.Kafka;
using Core.OpenTelemetry;
using Core.Serialization.SystemTextJson;
using Core.WebApi.Middlewares.ExceptionHandling;
using Core.WebApi.OptimisticConcurrency;
using ECommerce.ServiceDefaults;
using JasperFx;

var builder = WebApplication.CreateBuilder(args);

builder.AddKafkaProducer<string, string>("kafka", settings =>
{
    settings.Config.AllowAutoCreateTopics = true;
});

builder
    .AddServiceDefaults(
        OpenTelemetryOptions.Build(options =>
            options
                .WithTracing(t =>
                        t.AddSource("Marten")
                            .AddSource(ActivitySourceProvider.DefaultSourceName)
                //.AddNpgsql()
                )
                .WithMetrics(t => t.AddMeter("Marten", ActivitySourceProvider.DefaultSourceName))
                .DisableConsoleExporter(true)
        ))
    .Services
    .AddNpgsqlDataSource(builder.Configuration.GetRequiredConnectionString("carts"))
    .AddECommerceOpenApi(
        "shopping_carts",
        "Shopping carts",
        "The customer's current shopping cart and its checkout"
    )
    .AddECommerceAsyncApi(
        "shopping_carts",
        "The customer's shopping cart. When the customer checks out, it publishes ShoppingCartCheckedOut for other modules.",
        events: ["ShoppingCartCheckedOut"]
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
    .AddCartsModule(builder.Configuration)
    .AddOptimisticConcurrencyMiddleware()
    .AddControllers()
    .AddJsonOptions(opt => opt.JsonSerializerOptions.WithDefaults());

var app = builder.Build();

app.UseExceptionHandler()
    .UseOptimisticConcurrencyMiddleware()
    .UseRouting()
    .UseAuthorization()
    .UseEndpoints(endpoints =>
    {
        endpoints.MapControllers();
        endpoints.MapCurrentShoppingCartEndpoints();
        endpoints.MapOpenApi();
        endpoints.MapAsyncApi();
        endpoints.MapECommerceApiReference(openApiDocument: "shopping_carts", asyncApiDocument: "shopping_carts");
    })
    .UseExceptionHandler();

app.Run();

public partial class Program;
