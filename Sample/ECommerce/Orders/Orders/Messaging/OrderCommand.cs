using System.Text.Json.Serialization;
using Orders.CustomerOrders;

namespace Orders.Messaging;

public record PlaceOrder(
    string OrderId,
    string CartId,
    Guid CustomerId,
    PricedProductItem[] ProductItems,
    double TotalPrice,
    DateTimeOffset? Now
);

public record RecordOrderPaymentAuthorization(
    string OrderId,
    string PaymentId,
    DateTimeOffset AuthorizedAt
);

public record RecordOrderStockReservation(
    string OrderId,
    string ShipmentId,
    DateTimeOffset ReservedAt
);

public record RecordOrderPackageSent(
    string OrderId,
    string Carrier,
    string TrackingNumber,
    DateTimeOffset SentAt
);

public record RecordOrderPaymentCapture(
    string OrderId,
    string PaymentId,
    DateTimeOffset CapturedAt
);

public record RecordOrderPaymentFailure(
    string OrderId,
    string PaymentId,
    DateTimeOffset FailedAt,
    DateTimeOffset? DueAt
);

public record RecordOrderShipmentFailure(
    string OrderId,
    CancellationReason Reason,
    DateTimeOffset FailedAt
);

[JsonConverter(typeof(JsonStringEnumConverter<CancellationReason>))]
public enum CancellationReason
{
    ProductWasOutOfStock,
    CouldNotShip,
    PaymentFailed,
    Requested
}

public record CloseUnpaidOrder(
    string OrderId,
    DateTimeOffset? Now
);

public record RetryOrderPayment(
    string OrderId,
    DateTimeOffset? Now
);

public record CancelOrder(
    string OrderId,
    CancellationReason CancellationReason,
    DateTimeOffset? Now
);
