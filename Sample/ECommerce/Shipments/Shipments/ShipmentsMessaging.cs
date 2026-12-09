using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Shipments.Messaging;

namespace Shipments;

public static class ShipmentsMessaging
{
    public const string Requests = "shipments-requests";
    public const string Responses = "shipments-responses";
    public const string Internal = "shipments-internal";

    internal static IServiceCollection AddShipmentsMessaging(this IServiceCollection services) =>
        services
            .AddSingleton(new MessageMapping()
                .Trust(typeof(ShipmentsMessageHandlers).Namespace!)
                .Register<ReserveStock>("orders:reserve_stock:v1")
                .Register<RequestFulfillment>("orders:request_fulfillment:v1")
                .Register<ReleaseStock>("orders:release_stock:v1")
                .Register<StockReserved>("shipments:stock_reserved:v1")
                .Register<PackageWasSent>("shipments:package_was_sent:v1")
                .Register<ShipmentFailed>("shipments:shipment_failed:v1"))
            .AddSingleton(new MessageChannel(Requests))
            .AddSingleton(new MessageChannel(Responses))
            .AddSingleton(new MessageChannel(Internal))
            .AddSingleton(new MessageRoutes()
                .RouteTarget<ReserveStock>(_ => Requests)
                .RouteTarget<RequestFulfillment>(_ => Requests)
                .RouteTarget<ReleaseStock>(_ => Requests)
                .Route<StockReserved>(@event => new RoutingTarget(Responses, RoutingKeyOf(@event.ReferenceId)))
                .Route<PackageWasSent>(@event => new RoutingTarget(Responses, RoutingKeyOf(@event.ReferenceId)))
                .Route<ShipmentFailed>(@event => new RoutingTarget(Responses, RoutingKeyOf(@event.ReferenceId)))
                .RouteTarget(MessageRoutes.InNamespace(typeof(ShipmentsMessageHandlers).Namespace!), Internal)
                .RouteKey<ReserveStock>(command => RoutingKeyOf(command.ReferenceId))
                .RouteKey<RequestFulfillment>(command => RoutingKeyOf(command.ShipmentId))
                .RouteKey<ConfirmPackageSent>(command => RoutingKeyOf(command.ShipmentId))
                .RouteKey<RejectFulfillment>(command => RoutingKeyOf(command.ShipmentId))
                .RouteKey<DeliverPackage>(command => RoutingKeyOf(command.ShipmentId))
                .RouteKey<ReleaseStock>(command => RoutingKeyOf(command.ShipmentId)));

    private static string RoutingKeyOf(string urn) =>
        string.Join('.', urn.Split(':', 4)[1..]);
}
