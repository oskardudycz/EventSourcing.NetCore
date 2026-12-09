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
using Payments;
using Payments.Api;
using Payments.Api.CheckoutSessions;

var builder = WebApplication.CreateBuilder(args);

builder.AddECommerceTelemetry(OpenTelemetryOptions.Build(options =>
    options
        .WithTracing(t => t.AddSource("Marten"))
        .WithMetrics(m => m.AddMeter("Marten"))
        .DisableConsoleExporter(true)
));

builder.Services
    .AddNpgsqlDataSource(builder.Configuration.GetRequiredConnectionString("payments"), dataSource => dataSource.TracingOnlyAppWork())
    .AddECommerceOpenApi(
        "payments",
        "Payments",
        "Checkout sessions at the payment provider, where the customer authorizes a payment"
    )
    .AddECommerceAsyncApi(
        "payments",
        "Payments through a payment provider. The customer authorizes a payment on the provider's page. The shop charges the customer later, or cancels the payment. It answers on payments-responses.",
        events: ["PaymentAuthorized", "PaymentCaptured", "PaymentFailed"]
    )
    .AddCoreServices()
    .AddExceptionHandler<ApiExceptionHandler>()
    .AddProblemDetails()
    .AddSingleton(new LongPollingDeadline(builder.Configuration.GetValue<TimeSpan>("Api:LongPolling:Deadline")))
    .AddPaymentsModule(builder.Configuration)
    .AddKafkaMessageBus(builder.Configuration, kafka => kafka
        .ConsumerGroup(PaymentsMessaging.Requests, topic: PaymentsMessaging.Requests)
        .ConsumerGroup(PaymentsMessaging.Internal, topic: PaymentsMessaging.Internal))
    .AddRabbitMQMessageBus(builder.Configuration, rabbit => rabbit
        .Queue(PaymentsMessaging.Requests, boundTo: PaymentsMessaging.Requests)
        .Queue(PaymentsMessaging.Internal, boundTo: PaymentsMessaging.Internal))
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
        endpoints.MapCheckoutSessionEndpoints();
        endpoints.MapControllers();
        endpoints.MapWorkshop();
        endpoints.MapMessagePublishing("payments");
        endpoints.MapOpenApi();
        endpoints.MapAsyncApi();
        endpoints.MapECommerceApiReference(openApiDocument: "payments", asyncApiDocument: "payments");
    });

app.MapDefaultEndpoints();

app.Run();

public partial class Program;
