using System.Text.Json.Serialization;

namespace Shipments.Messaging;

public record StockReserved(
    string ShipmentId,
    string ReferenceId,
    DateTimeOffset ReservedAt
);

public record PackageWasSent(
    string ShipmentId,
    string ReferenceId,
    string Carrier,
    string TrackingNumber,
    DateTimeOffset SentAt
);

public record ShipmentFailed(
    string ShipmentId,
    string ReferenceId,
    ShipmentFailed.FailureReason Reason,
    DateTimeOffset FailedAt
)
{
    [JsonConverter(typeof(JsonStringEnumConverter<FailureReason>))]
    public enum FailureReason
    {
        ProductsOutOfStock,
        FulfillmentRejected
    }
}
