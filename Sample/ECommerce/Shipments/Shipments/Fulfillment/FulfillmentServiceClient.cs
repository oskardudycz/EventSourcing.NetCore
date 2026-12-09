using Core.Events;
using Microsoft.Extensions.Logging;
using Shipments.Messaging;
using static Shipments.Messaging.ShipmentEvent;

namespace Shipments.Fulfillment;

public class FulfillmentServiceClient(
    IFulfillmentService fulfillmentService,
    ILogger<FulfillmentServiceClient> logger
): IEventHandler<FulfillmentRequested>
{
    public async Task Handle(FulfillmentRequested @event, CancellationToken ct)
    {
        try
        {
            await fulfillmentService.Request(new ShipmentId(@event.ShipmentId), @event.ProductItems, ct);
        }
        catch (Exception failedRequest) when (failedRequest is not OperationCanceledException)
        {
            logger.LogError(failedRequest, "Requesting fulfillment for shipment {ShipmentId} failed", @event.ShipmentId);
        }
    }
}
