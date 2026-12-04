using Core.Commands;
using Core.Events;
using Core.Marten.Repository;
using JasperFx.Events.Projections;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Orders.Orders.CancellingOrder;
using Orders.Orders.CompletingOrder;
using Orders.Orders.GettingOrderStatus;
using Orders.Orders.GettingPending;
using Orders.Orders.InitializingOrder;
using Orders.Orders.RecordingOrderPayment;
using Orders.Payments.FinalizingPayment;
using Orders.Shipments.OutOfStockProduct;
using Orders.Shipments.SendingPackage;
using static Core.Events.TimeHasPassed;
using static Orders.Orders.OrderEvent;
using ShoppingCartCheckedOut = Orders.Messaging.ShoppingCartCheckedOut;

namespace Orders.Orders;

internal static class OrdersConfig
{
    internal static IServiceCollection AddOrders(this IServiceCollection services) =>
        services
            .AddMartenRepository<Order>()
            .AddCommandHandlers()
            .AddEventHandlers();

    private static IServiceCollection AddCommandHandlers(this IServiceCollection services) =>
        services.AddCommandHandler<InitializeOrder, HandleInitializeOrder>()
            .AddCommandHandler<RecordOrderPayment, HandleRecordOrderPayment>()
            .AddCommandHandler<CompleteOrder, HandleCompleteOrder>()
            .AddCommandHandler<CancelOrder, HandleCancelOrder>();

    private static IServiceCollection AddEventHandlers(this IServiceCollection services) =>
        services.AddEventHandler<ShoppingCartCheckedOut, OrderSaga>()
            .AddEventHandler<OrderInitiated, OrderSaga>()
            .AddEventHandler<PaymentFinalized, OrderSaga>()
            .AddEventHandler<PackageWasSent, OrderSaga>()
            .AddEventHandler<ProductWasOutOfStock, OrderSaga>()
            .AddEventHandler<OrderCancelled, OrderSaga>()
            .AddEventHandler<OrderPaymentRecorded, OrderSaga>()
            .AddEventHandler<MinuteHasPassed, HandleCancelOrder>();

    internal static void ConfigureOrders(this StoreOptions options)
    {
        // Snapshots
        options.Projections.LiveStreamAggregation<Order>();
        options.Projections.Add<OrderDetailsProjection>(ProjectionLifecycle.Inline);
        options.Projections.Add<PendingOrdersProjection>(ProjectionLifecycle.Inline);
    }
}
