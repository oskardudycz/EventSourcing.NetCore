using Bielu.AspNetCore.AsyncApi.Extensions;
using Carts;
using Carts.Api;
using Carts.Api.CurrentShoppingCarts;
using Carts.Api.Shop;
using Core;
using Core.Configuration;
using Core.Kafka;
using Core.OpenTelemetry;
using ECommerce.ServiceDefaults;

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
    .AddExceptionHandler<ApiExceptionHandler>()
    .AddProblemDetails()
    .AddSingleton(new LongPollingDeadline(builder.Configuration.GetValue<TimeSpan>("Api:LongPolling:Deadline")))
    .AddSingleton(builder.Configuration.GetRequiredConfig<ShopLayout>("Shop"))
    .AddCartsModule(builder.Configuration)
    .AddControllersWithViews();

var app = builder.Build();

app.UseExceptionHandler()
    .UseStaticFiles()
    .UseRouting()
    .UseEndpoints(endpoints =>
    {
        endpoints.MapCurrentShoppingCartEndpoints();
        endpoints.MapControllers();
        endpoints.MapOpenApi();
        endpoints.MapAsyncApi();
        endpoints.MapECommerceApiReference(openApiDocument: "shopping_carts", asyncApiDocument: "shopping_carts");
    });

app.Run();

public partial class Program;
