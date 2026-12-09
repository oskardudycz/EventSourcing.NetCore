using System.Text.Json.Serialization;
using Orders.Messaging;
using static Orders.Messaging.OrderEvent;

namespace Orders;

public record Order(
    OrderId? OrderId,
    double TotalPrice,
    Order.OrderStatus? Status,
    Order.PaymentProgress? Payment,
    Order.ShipmentProgress? Shipment,
    string? PaymentId,
    string? ShipmentId,
    int PaymentAttempts,
    DateTimeOffset? DueAt,
    CancellationReason? ShipmentFailureReason
)
{
    public enum OrderStatus
    {
        Opened,
        Confirmed,
        Completed,
        ClosedUnpaid,
        Canceled
    }

    public enum PaymentProgress
    {
        Pending,
        Authorized,
        Captured,
        Failed,
        Retrying
    }

    public enum ShipmentProgress
    {
        Pending,
        Reserved,
        Sent,
        Rejected,
        Failed
    }

    [JsonConverter(typeof(JsonStringEnumConverter<PaymentStatus>))]
    public enum PaymentStatus
    {
        NotAuthorized,
        Authorized
    }

    [JsonConverter(typeof(JsonStringEnumConverter<ShipmentStatus>))]
    public enum ShipmentStatus
    {
        NotReserved,
        Reserved
    }

    public static Order Initial() => new(null, 0, null, null, null, null, null, 0, null, null);

    public bool IsOpen => Status is OrderStatus.Opened or OrderStatus.Confirmed;

    public bool HasShipped => Shipment == ShipmentProgress.Sent;

    public bool CanStillBePaid => Status == OrderStatus.Opened || Status == OrderStatus.Confirmed && HasShipped;

    public static Order Evolve(Order state, OrderEvent @event) =>
        @event switch
        {
            OrderPlaced placed =>
                state with
                {
                    OrderId = placed.OrderId,
                    TotalPrice = placed.TotalPrice,
                    Status = OrderStatus.Opened,
                    Payment = PaymentProgress.Pending,
                    Shipment = ShipmentProgress.Pending,
                    PaymentId = Messaging.PaymentId.DerivedFrom(placed.OrderId.Value).Value,
                    PaymentAttempts = 1
                },
            OrderPaymentAuthorized authorized =>
                state with { Payment = PaymentProgress.Authorized, PaymentId = authorized.PaymentId },
            OrderStockReserved reserved =>
                state with { Shipment = ShipmentProgress.Reserved, ShipmentId = reserved.ShipmentId },
            OrderConfirmed => state with { Status = OrderStatus.Confirmed },
            OrderPaymentCaptured => state with { Payment = PaymentProgress.Captured },
            OrderPackageSent => state with { Shipment = ShipmentProgress.Sent },
            OrderPaymentDue => state,
            OrderPaymentFailed failed => state with { Payment = PaymentProgress.Failed, DueAt = failed.DueAt },
            OrderShipmentFailed failed =>
                state with
                {
                    Shipment = failed.Reason == CancellationReason.CouldNotShip
                        ? ShipmentProgress.Rejected
                        : ShipmentProgress.Failed,
                    ShipmentFailureReason = failed.Reason
                },
            OrderPaymentRetried retried =>
                state with
                {
                    Payment = PaymentProgress.Retrying,
                    PaymentId = retried.PaymentId,
                    PaymentAttempts = state.PaymentAttempts + 1
                },
            OrderPaymentReleaseRequested => state with { Payment = PaymentProgress.Authorized },
            OrderStockReleaseRequested => state with { Shipment = ShipmentProgress.Reserved },
            OrderClosedUnpaid => state with { Status = OrderStatus.ClosedUnpaid },
            OrderCompleted => state with { Status = OrderStatus.Completed },
            OrderCanceled => state with { Status = OrderStatus.Canceled },
            _ => state
        };
}
