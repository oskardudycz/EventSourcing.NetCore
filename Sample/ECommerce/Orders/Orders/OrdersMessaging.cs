using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Orders.Orders;
using Orders.Orders.CancellingOrder;
using Orders.Orders.CompletingOrder;
using Orders.Orders.InitializingOrder;
using Orders.Orders.RecordingOrderPayment;
using Orders.Payments.DiscardingPayment;
using Orders.Payments.FailingPayment;
using Orders.Payments.FinalizingPayment;
using Orders.Payments.RequestingPayment;
using Orders.Shipments.OutOfStockProduct;
using Orders.Shipments.SendingPackage;
using ShoppingCartCheckedOut = Orders.Messaging.ShoppingCartCheckedOut;

namespace Orders;

public static class OrdersMessaging
{
    public const string Internal = "orders-internal";
    public const string ShoppingCartsExternal = "orders-shopping_carts-external";
    public const string PaymentsResponses = "orders-payments-responses";
    public const string ShipmentsResponses = "orders-shipments-responses";
    public const string PaymentsRequests = "payments-requests";
    public const string ShipmentsRequests = "shipments-requests";

    internal static IServiceCollection AddOrdersMessaging(this IServiceCollection services) =>
        services
            .AddSingleton(new MessageMapping()
                .Trust(
                    typeof(InitializeOrder).Namespace!,
                    typeof(RecordOrderPayment).Namespace!,
                    typeof(CompleteOrder).Namespace!,
                    typeof(CancelOrder).Namespace!
                )
                .Register<ShoppingCartCheckedOut>("shopping_carts.shopping_cart_checked_out:v1")
                .Register<RequestPayment>("orders.request_payment:v1")
                .Register<DiscardPayment>("orders.discard_payment:v1")
                .Register<SendPackage>("orders.send_package:v1")
                .Register<PaymentFinalized>("payments.payment_finalized:v1")
                .Register<PaymentFailed>("payments.payment_failed:v1")
                .Register<PackageWasSent>("shipments.package_was_sent:v1")
                .Register<ProductWasOutOfStock>("shipments.product_was_out_of_stock:v1"))
            .AddSingleton(new MessageChannel(Internal))
            .AddSingleton(MessageChannel.OfAnotherModule(PaymentsRequests))
            .AddSingleton(MessageChannel.OfAnotherModule(ShipmentsRequests))
            .AddSingleton(new MessageQueue(Internal, Internal, "#"))
            .AddSingleton(new MessageQueue(ShoppingCartsExternal, "shopping_carts-external", "#"))
            .AddSingleton(new MessageQueue(PaymentsResponses, "payments-responses", "#"))
            .AddSingleton(new MessageQueue(ShipmentsResponses, "shipments-responses", "#"))
            .AddSingleton(new MessageRoutes()
                .RouteTarget(MessageRoutes.InNamespace(typeof(Order).Namespace!), Internal)
                .RouteKey<InitializeOrder>(command => command.OrderId)
                .RouteKey<RecordOrderPayment>(command => command.OrderId)
                .RouteKey<CompleteOrder>(command => command.OrderId)
                .RouteKey<CancelOrder>(command => command.OrderId)
                .RouteTarget<RequestPayment>(_ => PaymentsRequests)
                .RouteKey<RequestPayment>(command => command.OrderId)
                .RouteTarget<DiscardPayment>(_ => PaymentsRequests)
                .RouteKey<DiscardPayment>(command => command.PaymentId)
                .RouteTarget<SendPackage>(_ => ShipmentsRequests)
                .RouteKey<SendPackage>(command => command.OrderId))
            .Subscribe<InitializeOrder, HandleInitializeOrder>(Internal)
            .Subscribe<RecordOrderPayment, HandleRecordOrderPayment>(Internal)
            .Subscribe<CompleteOrder, HandleCompleteOrder>(Internal)
            .Subscribe<CancelOrder, HandleCancelOrder>(Internal)
            .Subscribe<ShoppingCartCheckedOut, OrderSaga>(ShoppingCartsExternal)
            .Subscribe<PaymentFinalized, OrderSaga>(PaymentsResponses)
            .Subscribe<PackageWasSent, OrderSaga>(ShipmentsResponses)
            .Subscribe<ProductWasOutOfStock, OrderSaga>(ShipmentsResponses);
}
