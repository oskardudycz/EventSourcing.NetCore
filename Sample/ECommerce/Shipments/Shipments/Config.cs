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
using Shipments.External;
using Shipments.Fulfillment;
using Shipments.Messaging;
using static Shipments.Messaging.ShipmentEvent;
using DemoProducts = Shipments.Sandbox.DemoProducts;
using SandboxWarehouse = Shipments.Sandbox.SandboxWarehouse;

namespace Shipments;

public static class Config
{
    public static IServiceCollection AddShipmentsModule(this IServiceCollection services, IConfiguration config) =>
        services
            .AddMarten(config, options =>
            {
                options.Projections.DaemonLockId = 444444;
                options.ConfigureShipments();
                options.DisableNpgsqlLogging = true;
                options.Events.StreamIdentity = StreamIdentity.AsString;
            })
            .UseNpgsqlDataSource()
            .Services
            .AddShipments();

    internal static void ConfigureShipments(this StoreOptions options)
    {
        options.Schema.For<ShipmentSummary>().Identity(summary => summary.ShipmentId);

        options.Projections.Add<ShipmentSummaryProjection>(ProjectionLifecycle.Inline);
    }

    private static IServiceCollection AddShipments(this IServiceCollection services) =>
        services
            .AddSingleton(sp => new SandboxWarehouse(
                sp.GetRequiredService<IMessageBus>(),
                sp.GetRequiredService<TimeProvider>(),
                [DemoProducts.SoldOut().Id]))
            .AddSingleton<IFulfillmentService>(sp => sp.GetRequiredService<SandboxWarehouse>())
            .AddSingleton<Func<ShipmentId, ProductItem, bool>>(sp =>
                sp.GetRequiredService<SandboxWarehouse>().IsInStock)
            .AddSingleton(sp => new CommandHandler<string, Shipment, ShipmentEvent>(
                sp.GetRequiredService<ISessionFactory>(),
                shipmentId => shipmentId,
                Shipment.Initial,
                Shipment.Evolve
            ))
            .AddSingleton<ShipmentFacade>()
            .AddSingleton<ShipmentSummaries>()
            .AddShipmentsMessaging()
            .AddCommandHandler<ReserveStock, ShipmentFacade>()
            .AddCommandHandler<RequestFulfillment, ShipmentFacade>()
            .AddCommandHandler<ReleaseStock, ShipmentFacade>()
            .AddCommandHandler<ConfirmPackageSent, ShipmentFacade>()
            .AddCommandHandler<RejectFulfillment, ShipmentFacade>()
            .AddCommandHandler<DeliverPackage, ShipmentFacade>()
            .AddEventHandler<ShipmentEvent.StockReserved, ShipmentExternalEventForwarder>()
            .AddEventHandler<ProductWasOutOfStock, ShipmentExternalEventForwarder>()
            .AddEventHandler<ShipmentEvent.PackageWasSent, ShipmentExternalEventForwarder>()
            .AddEventHandler<FulfillmentRejected, ShipmentExternalEventForwarder>()
            .AddEventHandler<FulfillmentRequested, FulfillmentServiceClient>();
}
