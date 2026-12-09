using Shipments.Messaging;
using static Shipments.Messaging.ShipmentEvent;

namespace Shipments;

public record Shipment(
    string? ShipmentId,
    ProductItem[]? ProductItems,
    ShipmentStatus? Status
)
{
    public static Shipment Initial() => new(null, null, null);

    public bool IsStockHeld =>
        Status is ShipmentStatus.Reserved or ShipmentStatus.FulfillmentRequested or ShipmentStatus.FulfillmentRejected;

    public static Shipment Evolve(Shipment state, ShipmentEvent @event) =>
        @event switch
        {
            ShipmentEvent.StockReserved reserved =>
                new Shipment(reserved.ShipmentId, reserved.ProductItems, ShipmentStatus.Reserved),
            ProductWasOutOfStock outOfStock =>
                new Shipment(outOfStock.ShipmentId, state.ProductItems, ShipmentStatus.ProductsOutOfStock),
            FulfillmentRequested => state with { Status = ShipmentStatus.FulfillmentRequested },
            FulfillmentRejected => state with { Status = ShipmentStatus.FulfillmentRejected },
            ShipmentEvent.PackageWasSent => state with { Status = ShipmentStatus.Sent },
            PackageWasDelivered => state with { Status = ShipmentStatus.Delivered },
            StockReleased => state with { Status = ShipmentStatus.Released },
            _ => state
        };
}

public enum ShipmentStatus
{
    Reserved,
    FulfillmentRequested,
    FulfillmentRejected,
    Sent,
    Delivered,
    Released,
    ProductsOutOfStock
}
