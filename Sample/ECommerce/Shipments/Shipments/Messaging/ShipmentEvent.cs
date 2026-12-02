namespace Shipments.Messaging;

public static class ShipmentEvent
{
    public record StockReserved(
        string ShipmentId,
        string ReferenceId,
        ProductItem[] ProductItems,
        DateTimeOffset ReservedAt
    );

    public record ProductWasOutOfStock(
        string ShipmentId,
        string ReferenceId,
        ProductItem[] ProductItems,
        DateTimeOffset AvailabilityCheckedAt
    );

    public record FulfillmentRequested(
        string ShipmentId,
        ProductItem[] ProductItems,
        DateTimeOffset RequestedAt
    );

    public record FulfillmentRejected(
        string ShipmentId,
        DateTimeOffset RejectedAt
    );

    public record PackageWasSent(
        string ShipmentId,
        string Carrier,
        string TrackingNumber,
        DateTimeOffset SentAt
    );

    public record PackageWasDelivered(
        string ShipmentId,
        DateTimeOffset DeliveredAt
    );

    public record StockReleased(
        string ShipmentId,
        DateTimeOffset ReleasedAt
    );
}
