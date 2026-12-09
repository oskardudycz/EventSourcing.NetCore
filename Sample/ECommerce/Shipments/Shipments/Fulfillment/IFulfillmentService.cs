using Shipments.Messaging;

namespace Shipments.Fulfillment;

public interface IFulfillmentService
{
    Task Request(ShipmentId shipmentId, ProductItem[] productItems, CancellationToken ct);
}
