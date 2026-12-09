using Core.Commands;
using Core.Events;
using Core.Marten;
using Core.Marten.Commands;
using Core.Messaging;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Payments.Authorization;
using Payments.Capture;
using Payments.External;
using Payments.Messaging;
using static Payments.Messaging.PaymentEvent;
using SandboxPaymentGateway = Payments.Sandbox.SandboxPaymentGateway;

namespace Payments;

public static class Config
{
    public static IServiceCollection AddPaymentsModule(this IServiceCollection services, IConfiguration config) =>
        services
            .AddMarten(config, options =>
            {
                options.Projections.DaemonLockId = 333333;
                options.ConfigurePayments();
                options.DisableNpgsqlLogging = true;
                options.Events.StreamIdentity = StreamIdentity.AsString;
            })
            .UseNpgsqlDataSource()
            .Services
            .AddPayments(config);

    internal static void ConfigurePayments(this StoreOptions options)
    {
        options.Schema.For<PendingPayment>().Identity(payment => payment.PaymentId);
        options.Schema.For<AuthorizedPayment>().Identity(payment => payment.PaymentId);
        options.Schema.For<PaymentSummary>().Identity(summary => summary.PaymentId);

        options.Projections.Add<PendingPaymentProjection>(ProjectionLifecycle.Inline);
        options.Projections.Add<AuthorizedPaymentProjection>(ProjectionLifecycle.Inline);
        options.Projections.Add<PaymentSummaryProjection>(ProjectionLifecycle.Inline);
    }

    private static IServiceCollection AddPayments(this IServiceCollection services, IConfiguration config)
    {
        services
            .AddSingleton(new PaymentValidity(config.GetValue<TimeSpan>("Payments:Validity")))
            .AddSingleton(sp => new SandboxPaymentGateway(
                sp.GetRequiredService<IMessageBus>(),
                sp.GetRequiredService<TimeProvider>(),
                config.GetValue<TimeSpan>("Sandbox:AuthorizationHold")))
            .AddSingleton<IPaymentGateway>(sp => sp.GetRequiredService<SandboxPaymentGateway>())
            .AddSingleton(sp => new CommandHandler<string, Payment, PaymentEvent>(
                sp.GetRequiredService<ISessionFactory>(),
                paymentId => paymentId,
                Payment.Initial,
                Payment.Evolve
            ))
            .AddSingleton<PaymentFacade>()
            .AddSingleton<PendingPayments>()
            .AddSingleton<AuthorizedPayments>()
            .AddSingleton<PaymentSummaries>()
            .AddSingleton<PaymentTimeoutWorker>()
            .AddSingleton<AuthorizationExpiryWorker>()
            .AddSingleton<ScheduledPaymentTimeoutWorker>()
            .AddSingleton<ScheduledAuthorizationExpiryWorker>()
            .AddPaymentsMessaging()
            .AddCommandHandler<AuthorizePayment, PaymentFacade>()
            .AddCommandHandler<CapturePayment, PaymentFacade>()
            .AddCommandHandler<CancelPayment, PaymentFacade>()
            .AddCommandHandler<ConfirmPaymentAuthorization, PaymentFacade>()
            .AddCommandHandler<ConfirmPaymentCapture, PaymentFacade>()
            .AddCommandHandler<FailPaymentCapture, PaymentFacade>()
            .AddCommandHandler<TimeOutPayment, PaymentFacade>()
            .AddCommandHandler<ExpirePaymentAuthorization, PaymentFacade>()
            .AddEventHandler<PaymentEvent.PaymentAuthorized, PaymentExternalEventForwarder>()
            .AddEventHandler<PaymentEvent.PaymentCaptured, PaymentExternalEventForwarder>()
            .AddEventHandler<PaymentCaptureFailed, PaymentExternalEventForwarder>()
            .AddEventHandler<PaymentTimedOut, PaymentExternalEventForwarder>()
            .AddEventHandler<PaymentAuthorizationExpired, PaymentExternalEventForwarder>()
            .AddEventHandler<PaymentCaptureRequested, CaptureGatewayClient>()
            .AddEventHandler<PaymentCanceled, AuthorizationGatewayClient>()
            .AddEventHandler<PaymentTimedOut, AuthorizationGatewayClient>();

        var workers = services.AddOptions<WorkersOptions>().Bind(config.GetSection("Workers"));

        if (config.GetValue("Workers:Scheduled", true))
        {
            workers
                .Validate(options => options.Interval > TimeSpan.Zero, "Workers:Interval must be a positive time span, such as 00:01:00, while Workers:Scheduled is on")
                .ValidateOnStart();
            services
                .AddHostedService(sp => sp.GetRequiredService<ScheduledPaymentTimeoutWorker>())
                .AddHostedService(sp => sp.GetRequiredService<ScheduledAuthorizationExpiryWorker>());
        }

        return services;
    }
}
