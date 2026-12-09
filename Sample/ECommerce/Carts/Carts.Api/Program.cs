using Bielu.AspNetCore.AsyncApi.Extensions;
using Carts;
using Carts.Api;
using Carts.Api.CurrentShoppingCarts;
using Carts.Api.Workshop;
using Core;
using Core.Configuration;
using Core.Kafka;
using Core.Marten;
using Core.Messaging;
using Core.OpenTelemetry;
using Core.RabbitMQ;
using ECommerce.ServiceDefaults;
using ECommerce.Workshop;
using Shop.Pages;

var builder = WebApplication.CreateBuilder(args);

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
    .AddNpgsqlDataSource(builder.Configuration.GetRequiredConnectionString("carts"), dataSource => dataSource.TracingOnlyAppWork())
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
    .AddCoreServices()
    .AddExceptionHandler<ApiExceptionHandler>()
    .AddProblemDetails()
    .AddSingleton(new LongPollingDeadline(builder.Configuration.GetValue<TimeSpan>("Api:LongPolling:Deadline")))
    .AddSingleton(builder.Configuration.GetRequiredConfig<ShopLayout>("Shop"))
    .AddCartsModule(builder.Configuration)
    .AddKafkaMessageBus(builder.Configuration)
    .AddRabbitMQMessageBus(builder.Configuration)
    .AddMessageBus(builder.Configuration)
    .AddWorkshop(builder.Configuration)
    .AddControllersWithViews();

WorkshopApps.AddWorkshopApps(builder.Services, builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler()
    .UseCustomerOfTheRequest()
    .UseStaticFiles()
    .UseRouting()
    .UseEndpoints(endpoints =>
    {
        endpoints.MapCurrentShoppingCartEndpoints();
        endpoints.MapControllers();
        endpoints.MapWorkshop();
        endpoints.MapMessagePublishing("shopping_carts");
        endpoints.MapOpenApi();
        endpoints.MapAsyncApi();
        endpoints.MapECommerceApiReference(openApiDocument: "shopping_carts", asyncApiDocument: "shopping_carts");
    });

app.MapDefaultEndpoints();

app.Run();

public partial class Program;
