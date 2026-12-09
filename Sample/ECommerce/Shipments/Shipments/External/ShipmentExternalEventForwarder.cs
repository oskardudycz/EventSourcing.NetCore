using Core.Events;
using Core.Messaging;
using Shipments.Messaging;
using static Shipments.Messaging.ShipmentEvent;

namespace Shipments.External;

public class ShipmentExternalEventForwarder(ShipmentSummaries summaries, IMessageBus messageBus):
    IEventHandler<ShipmentEvent.StockReserved>,
    IEventHandler<ProductWasOutOfStock>,
    IEventHandler<ShipmentEvent.PackageWasSent>,
    IEventHandler<FulfillmentRejected>
{
    public Task Handle(ShipmentEvent.StockReserved @event, CancellationToken ct) =>
        messageBus.Publish(
            [new Messaging.StockReserved(@event.ShipmentId, @event.ReferenceId, @event.ReservedAt)], ct);

    public async Task Handle(ShipmentEvent.PackageWasSent @event, CancellationToken ct) =>
        await messageBus.Publish(
            [
                new Messaging.PackageWasSent(
                    @event.ShipmentId,
                    await ReferenceIdOf(@event.ShipmentId, ct),
                    @event.Carrier,
                    @event.TrackingNumber,
                    @event.SentAt)
            ],
            ct);

    public Task Handle(ProductWasOutOfStock @event, CancellationToken ct) =>
        messageBus.Publish(
            [
                new ShipmentFailed(
                    @event.ShipmentId,
                    @event.ReferenceId,
                    ShipmentFailed.FailureReason.ProductsOutOfStock,
                    @event.AvailabilityCheckedAt)
            ],
            ct);

    public async Task Handle(FulfillmentRejected @event, CancellationToken ct) =>
        await messageBus.Publish(
            [
                new ShipmentFailed(
                    @event.ShipmentId,
                    await ReferenceIdOf(@event.ShipmentId, ct),
                    ShipmentFailed.FailureReason.FulfillmentRejected,
                    @event.RejectedAt)
            ],
            ct);

    private async Task<string> ReferenceIdOf(string shipmentId, CancellationToken ct) =>
        (await summaries.Get(new ShipmentId(shipmentId), ct))?.ReferenceId
        ?? throw new InvalidOperationException($"Shipment '{shipmentId}' has no summary yet");
}
