using System.Net;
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
using Microsoft.Extensions.Http.Resilience;
using Orders;
using Orders.Api;
using Orders.Api.CustomerOrders;
using Orders.Api.Payments;
using Polly;
using Shop.Pages;

var builder = WebApplication.CreateBuilder(args);

builder
    .AddServiceDefaults(OpenTelemetryOptions.Build(options =>
        options
            .WithTracing(t => t.AddSource("Marten"))
            .WithMetrics(m => m.AddMeter("Marten"))
            .DisableConsoleExporter(true)
    ))
    .Services
    .AddNpgsqlDataSource(builder.Configuration.GetRequiredConnectionString("orders"), dataSource => dataSource.TracingOnlyAppWork())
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
    .AddCoreServices()
    .AddExceptionHandler<ApiExceptionHandler>()
    .AddProblemDetails()
    .AddSingleton(new LongPollingDeadline(builder.Configuration.GetValue<TimeSpan>("Api:LongPolling:Deadline")))
    .AddSingleton(builder.Configuration.GetRequiredConfig<ShopLayout>("Shop"))
    .AddOrdersModule(builder.Configuration)
    .AddKafkaMessageBus(builder.Configuration, kafka => kafka
        .ConsumerGroup(OrdersMessaging.PaymentsResponses, topic: "payments-responses",
            keys: OrdersMessaging.ResponsesForOrders)
        .ConsumerGroup(OrdersMessaging.ShipmentsResponses, topic: "shipments-responses",
            keys: OrdersMessaging.ResponsesForOrders)
        .ConsumerGroup(OrdersMessaging.ShoppingCartsExternal, topic: "shopping_carts-external")
        .ConsumerGroup(OrdersMessaging.Internal, topic: OrdersMessaging.Internal))
    .AddRabbitMQMessageBus(builder.Configuration, rabbit => rabbit
        .Queue(OrdersMessaging.PaymentsResponses, boundTo: "payments-responses",
            pattern: OrdersMessaging.ResponsesForOrders)
        .Queue(OrdersMessaging.ShipmentsResponses, boundTo: "shipments-responses",
            pattern: OrdersMessaging.ResponsesForOrders)
        .Queue(OrdersMessaging.ShoppingCartsExternal, boundTo: "shopping_carts-external")
        .Queue(OrdersMessaging.Internal, boundTo: OrdersMessaging.Internal))
    .AddMessageBus(builder.Configuration)
    .AddOrderStatusDatabaseFaults()
    .AddWorkshop(builder.Configuration)
    .AddControllersWithViews();

builder.Services.AddHttpClient<PaymentsClient>(client =>
        client.BaseAddress = builder.Configuration.GetValue<Uri>("Payments:BaseAddress"))
    .RemoveAllResilienceHandlers()
    .AddResilienceHandler("payments", pipeline => pipeline.AddRetry(new HttpRetryStrategyOptions
    {
        MaxRetryAttempts = RetryBackOff.Retries,
        Delay = builder.Configuration.GetValue("Payments:Retry:InitialInterval", TimeSpan.FromSeconds(1)),
        BackoffType = DelayBackoffType.Exponential,
        UseJitter = true,
        ShouldHandle = arguments => ValueTask.FromResult(
            arguments.Outcome.Exception is HttpRequestException
            || arguments.Outcome.Result?.StatusCode is HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout)
    }));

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
        endpoints.MapCustomerOrderEndpoints();
        endpoints.MapMessagePublishing("orders");
        endpoints.MapOpenApi();
        endpoints.MapAsyncApi();
        endpoints.MapECommerceApiReference(openApiDocument: "orders", asyncApiDocument: "orders");
    });

app.MapDefaultEndpoints();

app.Run();

public partial class Program;
