using Shipments.Messaging;
using static Shipments.Messaging.ShipmentEvent;

namespace Shipments;

public static class ShipmentDecider
{
    private static readonly ShipmentEvent[] NoEvents = [];

    public static ShipmentEvent[] Decide(object command, Shipment state) =>
        command switch
        {
            ReserveStock reserve => ReserveStock(reserve, state),
            RequestFulfillment request => RequestFulfillment(request, state),
            ConfirmPackageSent sent => ConfirmSent(sent, state),
            RejectFulfillment reject => RejectFulfillment(reject, state),
            DeliverPackage deliver => Deliver(deliver, state),
            ReleaseStock release => ReleaseStock(release, state),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, null)
        };

    public static ShipmentEvent[] ReserveStock(ReserveStock command, Shipment state)
    {
        if (state.Status != null)
            return NoEvents;

        var shipmentId = ShipmentId.DerivedFrom(command.ReferenceId).Value;
        var productItems = command.ProductItems;
        var now = command.Now.GetValueOrDefault();

        if (productItems.Length == 0 || command.ProductsAvailable != true)
            return [new ProductWasOutOfStock(shipmentId, command.ReferenceId, productItems, now)];

        return [new ShipmentEvent.StockReserved(shipmentId, command.ReferenceId, productItems, now)];
    }

    public static ShipmentEvent[] RequestFulfillment(RequestFulfillment command, Shipment state)
    {
        if (state.Status != ShipmentStatus.Reserved)
            return NoEvents;

        return [new FulfillmentRequested(state.ShipmentId!, state.ProductItems!, command.Now.GetValueOrDefault())];
    }

    public static ShipmentEvent[] ConfirmSent(ConfirmPackageSent command, Shipment state)
    {
        if (state.Status != ShipmentStatus.FulfillmentRequested)
            return NoEvents;

        return
        [
            new ShipmentEvent.PackageWasSent(
                state.ShipmentId!, command.Carrier, command.TrackingNumber, command.Now.GetValueOrDefault())
        ];
    }

    public static ShipmentEvent[] RejectFulfillment(RejectFulfillment command, Shipment state)
    {
        if (state.Status != ShipmentStatus.FulfillmentRequested)
            return NoEvents;

        return [new FulfillmentRejected(state.ShipmentId!, command.Now.GetValueOrDefault())];
    }

    public static ShipmentEvent[] Deliver(DeliverPackage command, Shipment state)
    {
        if (state.Status != ShipmentStatus.Sent)
            return NoEvents;

        return [new PackageWasDelivered(state.ShipmentId!, command.Now.GetValueOrDefault())];
    }

    public static ShipmentEvent[] ReleaseStock(ReleaseStock command, Shipment state)
    {
        if (!state.IsStockHeld)
            return NoEvents;

        return [new StockReleased(state.ShipmentId!, command.Now.GetValueOrDefault())];
    }
}
