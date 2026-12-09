using Core.Commands;
using Core.Events;
using Core.Marten;
using Core.Marten.Commands;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Orders.CustomerOrders;
using Orders.Messaging;
using Orders.OrderStatuses;
using Orders.Pending;
using Orders.Unpaid;
using static Orders.Messaging.OrderEvent;

namespace Orders;

public static class Config
{
    public static IServiceCollection AddOrdersModule(this IServiceCollection services, IConfiguration config) =>
        services
            .AddMarten(config, options =>
            {
                options.Projections.DaemonLockId = 44444;
                options.ConfigureOrders();
                options.DisableNpgsqlLogging = true;
                options.Events.StreamIdentity = StreamIdentity.AsString;
            })
            .UseNpgsqlDataSource()
            .AddOrderStatusesSubscription()
            .Services
            .AddOrders(config);

    internal static void ConfigureOrders(this StoreOptions options)
    {
        options.Schema.For<CustomerOrderDocument>().Identity(order => order.Id)
            .Metadata(metadata => metadata.Revision.MapTo(order => order.Version));
        options.Schema.For<OrderStatusDocument>().Identity(status => status.Id)
            .Duplicate(status => status.TrackingNumber, pgType: "varchar(255)");
        options.Schema.For<PendingOrder>().Identity(order => order.Id);
        options.Schema.For<OrderAwaitingPayment>().Identity(order => order.Id);

        options.Projections.Add<CustomerOrderProjection>(ProjectionLifecycle.Inline);
        options.Projections.Add<PendingOrderProjection>(ProjectionLifecycle.Inline);
        options.Projections.Add<OrderAwaitingPaymentProjection>(ProjectionLifecycle.Inline);
    }

    internal static MartenServiceCollectionExtensions.MartenConfigurationExpression AddOrderStatusesSubscription(
        this MartenServiceCollectionExtensions.MartenConfigurationExpression marten) =>
        marten.AddSubscriptionWithServices<OrderStatusesSubscription>(
            ServiceLifetime.Singleton,
            options => options.Name = "order-statuses"
        );

    private static IServiceCollection AddOrders(this IServiceCollection services, IConfiguration config)
    {
        services
            .AddSingleton(new PaymentTerms(config.GetValue<TimeSpan>("Orders:PaymentTerms")))
            .AddSingleton<PendingOrders>()
            .AddSingleton<OrdersAwaitingPayment>()
            .AddSingleton<CustomerOrders.CustomerOrders>()
            .AddSingleton<OrderStatuses.OrderStatuses>()
            .AddSingleton<OrderMetrics>()
            .AddSingleton(sp => new CommandHandler<OrderId, Order, OrderEvent>(
                sp.GetRequiredService<ISessionFactory>(),
                OrderFacade.MapToStreamId,
                Order.Initial,
                Order.Evolve,
                sp.GetRequiredService<OrderMetrics>().Appended
            ))
            .AddSingleton<OrderFacade>()
            .AddSingleton<UnpaidOrdersWorker>()
            .AddSingleton<ScheduledUnpaidOrdersWorker>()
            .AddOrdersMessaging()
            .AddCommandHandler<PlaceOrder, OrderFacade>()
            .AddCommandHandler<RecordOrderPaymentAuthorization, OrderFacade>()
            .AddCommandHandler<RecordOrderStockReservation, OrderFacade>()
            .AddCommandHandler<RecordOrderPackageSent, OrderFacade>()
            .AddCommandHandler<RecordOrderPaymentCapture, OrderFacade>()
            .AddCommandHandler<RecordOrderPaymentFailure, OrderFacade>()
            .AddCommandHandler<RecordOrderShipmentFailure, OrderFacade>()
            .AddCommandHandler<CloseUnpaidOrder, OrderFacade>()
            .AddEventHandler<ShoppingCartCheckedOut, OrderSaga>()
            .AddEventHandler<PaymentAuthorized, OrderSaga>()
            .AddEventHandler<PaymentCaptured, OrderSaga>()
            .AddEventHandler<PaymentFailed, OrderSaga>()
            .AddEventHandler<StockReserved, OrderSaga>()
            .AddEventHandler<PackageWasSent, OrderSaga>()
            .AddEventHandler<ShipmentFailed, OrderSaga>()
            .AddEventHandler<OrderPlaced, OrderSaga>()
            .AddEventHandler<OrderConfirmed, OrderSaga>()
            .AddEventHandler<OrderPaymentDue, OrderSaga>()
            .AddEventHandler<OrderPaymentRetried, OrderSaga>()
            .AddEventHandler<OrderCanceled, OrderSaga>()
            .AddEventHandler<OrderPaymentReleaseRequested, OrderSaga>()
            .AddEventHandler<OrderStockReleaseRequested, OrderSaga>();

        var workers = services.AddOptions<WorkersOptions>().Bind(config.GetSection("Workers"));

        if (config.GetValue("Workers:Scheduled", true))
        {
            workers
                .Validate(options => options.Interval > TimeSpan.Zero, "Workers:Interval must be a positive time span, such as 00:01:00, while Workers:Scheduled is on")
                .ValidateOnStart();
            services.AddHostedService(sp => sp.GetRequiredService<ScheduledUnpaidOrdersWorker>());
        }

        return services;
    }
}
