using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Shipments.Packages;
using Shipments.Packages.Events.External;
using Shipments.Packages.Requests;

namespace Shipments;

public static class ShipmentsMessaging
{
    public const string Requests = "shipments-requests";
    public const string Responses = "shipments-responses";
    public const string OrdersShipmentsResponses = "orders-shipments-responses";

    internal static IServiceCollection AddShipmentsMessaging(this IServiceCollection services) =>
        services
            .AddSingleton(new MessageMapping()
                .Register<SendPackage>("orders.send_package:v1")
                .Register<PackageWasSent>("shipments.package_was_sent:v1")
                .Register<ProductWasOutOfStock>("shipments.product_was_out_of_stock:v1"))
            .AddSingleton(new MessageChannel(Requests))
            .AddSingleton(new MessageChannel(Responses))
            .AddSingleton(new MessageQueue(Requests, Requests, "#"))
            .AddSingleton(new MessageQueue(OrdersShipmentsResponses, Responses, "#"))
            .AddSingleton(new MessageRoutes()
                .RouteTarget<PackageWasSent>(_ => Responses)
                .RouteKey<PackageWasSent>(sent => sent.OrderId)
                .RouteTarget<ProductWasOutOfStock>(_ => Responses)
                .RouteKey<ProductWasOutOfStock>(outOfStock => outOfStock.OrderId))
            .Subscribe<SendPackage, HandleSendPackage>(Requests);
}
