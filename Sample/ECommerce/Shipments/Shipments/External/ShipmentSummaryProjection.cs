using Marten.Events.Aggregation;
using static Shipments.Messaging.ShipmentEvent;

namespace Shipments.External;

public class ShipmentSummaryProjection: SingleStreamProjection<ShipmentSummary, string>
{
    public ShipmentSummary Create(StockReserved reserved) =>
        new(reserved.ShipmentId, reserved.ReferenceId);

    public ShipmentSummary Create(ProductWasOutOfStock outOfStock) =>
        new(outOfStock.ShipmentId, outOfStock.ReferenceId);
}
