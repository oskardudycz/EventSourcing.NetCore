using Core.Ids;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Orders.Messaging;

namespace Orders;

public static class OrdersMessaging
{
    public const string Internal = "orders-internal";
    public const string ShoppingCartsExternal = "orders-shopping_carts-external";
    public const string PaymentsResponses = "orders-payments-responses";
    public const string ShipmentsResponses = "orders-shipments-responses";
    public const string ResponsesForOrders = "ecommerce.order.*";
    public const string PaymentsRequests = "payments-requests";
    public const string ShipmentsRequests = "shipments-requests";

    internal static IServiceCollection AddOrdersMessaging(this IServiceCollection services) =>
        services
            .AddSingleton(new MessageMapping()
                .Trust(typeof(PlaceOrder).Namespace!)
                .Register<ShoppingCartCheckedOut>("shopping_carts:shopping_cart_checked_out:v1")
                .Register<AuthorizePayment>("orders:authorize_payment:v1")
                .Register<CapturePayment>("orders:capture_payment:v1")
                .Register<CancelPayment>("orders:cancel_payment:v1")
                .Register<PaymentAuthorized>("payments:payment_authorized:v1")
                .Register<PaymentCaptured>("payments:payment_captured:v1")
                .Register<PaymentFailed>("payments:payment_failed:v1")
                .Register<ReserveStock>("orders:reserve_stock:v1")
                .Register<RequestFulfillment>("orders:request_fulfillment:v1")
                .Register<ReleaseStock>("orders:release_stock:v1")
                .Register<StockReserved>("shipments:stock_reserved:v1")
                .Register<PackageWasSent>("shipments:package_was_sent:v1")
                .Register<ShipmentFailed>("shipments:shipment_failed:v1"))
            .AddSingleton(new MessageChannel(Internal))
            .AddSingleton(MessageChannel.OfAnotherModule(PaymentsRequests))
            .AddSingleton(MessageChannel.OfAnotherModule(ShipmentsRequests))
            .AddSingleton(new MessageRoutes()
                .RouteTarget<AuthorizePayment>(_ => PaymentsRequests)
                .RouteTarget<CapturePayment>(_ => PaymentsRequests)
                .RouteTarget<CancelPayment>(_ => PaymentsRequests)
                .RouteTarget<ReserveStock>(_ => ShipmentsRequests)
                .RouteTarget<RequestFulfillment>(_ => ShipmentsRequests)
                .RouteTarget<ReleaseStock>(_ => ShipmentsRequests)
                .RouteTarget(MessageRoutes.InNamespace(typeof(PlaceOrder).Namespace!), Internal)
                .RouteKey<AuthorizePayment>(command => Urns.RoutingKeyOf(command.PaymentId))
                .RouteKey<CapturePayment>(command => Urns.RoutingKeyOf(command.PaymentId))
                .RouteKey<CancelPayment>(command => Urns.RoutingKeyOf(command.PaymentId))
                .RouteKey<ReserveStock>(command => Urns.RoutingKeyOf(command.ReferenceId))
                .RouteKey<RequestFulfillment>(command => Urns.RoutingKeyOf(command.ShipmentId))
                .RouteKey<ReleaseStock>(command => Urns.RoutingKeyOf(command.ShipmentId))
                .RouteKey<PlaceOrder>(command => Urns.RoutingKeyOf(command.OrderId))
                .RouteKey<RecordOrderPaymentAuthorization>(command => Urns.RoutingKeyOf(command.OrderId))
                .RouteKey<RecordOrderStockReservation>(command => Urns.RoutingKeyOf(command.OrderId))
                .RouteKey<RecordOrderPackageSent>(command => Urns.RoutingKeyOf(command.OrderId))
                .RouteKey<RecordOrderPaymentCapture>(command => Urns.RoutingKeyOf(command.OrderId))
                .RouteKey<RecordOrderPaymentFailure>(command => Urns.RoutingKeyOf(command.OrderId))
                .RouteKey<RecordOrderShipmentFailure>(command => Urns.RoutingKeyOf(command.OrderId))
                .RouteKey<RetryOrderPayment>(command => Urns.RoutingKeyOf(command.OrderId))
                .RouteKey<CloseUnpaidOrder>(command => Urns.RoutingKeyOf(command.OrderId))
                .RouteKey<CancelOrder>(command => Urns.RoutingKeyOf(command.OrderId)));
}
