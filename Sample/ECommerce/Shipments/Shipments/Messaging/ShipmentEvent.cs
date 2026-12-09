namespace Shipments.Messaging;

public abstract record ShipmentEvent
{
    public record StockReserved(
        string ShipmentId,
        string ReferenceId,
        ProductItem[] ProductItems,
        DateTimeOffset ReservedAt
    ): ShipmentEvent;

    public record ProductWasOutOfStock(
        string ShipmentId,
        string ReferenceId,
        ProductItem[] ProductItems,
        DateTimeOffset AvailabilityCheckedAt
    ): ShipmentEvent;

    public record FulfillmentRequested(
        string ShipmentId,
        ProductItem[] ProductItems,
        DateTimeOffset RequestedAt
    ): ShipmentEvent;

    public record FulfillmentRejected(
        string ShipmentId,
        DateTimeOffset RejectedAt
    ): ShipmentEvent;

    public record PackageWasSent(
        string ShipmentId,
        string Carrier,
        string TrackingNumber,
        DateTimeOffset SentAt
    ): ShipmentEvent;

    public record PackageWasDelivered(
        string ShipmentId,
        DateTimeOffset DeliveredAt
    ): ShipmentEvent;

    public record StockReleased(
        string ShipmentId,
        DateTimeOffset ReleasedAt
    ): ShipmentEvent;
}
