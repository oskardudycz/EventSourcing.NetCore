using Orders.CustomerOrders;

namespace Orders.Messaging;

public abstract record OrderEvent
{
    public record OrderPlaced(
        OrderId OrderId,
        string CartId,
        Guid CustomerId,
        PricedProductItem[] ProductItems,
        double TotalPrice,
        DateTimeOffset PlacedAt
    ): OrderEvent;

    public record OrderPaymentAuthorized(OrderId OrderId, string PaymentId, DateTimeOffset AuthorizedAt): OrderEvent;

    public record OrderStockReserved(OrderId OrderId, string ShipmentId, DateTimeOffset ReservedAt): OrderEvent;

    public record OrderConfirmed(OrderId OrderId, string PaymentId, string ShipmentId, DateTimeOffset ConfirmedAt)
        : OrderEvent;

    public record OrderPaymentCaptured(OrderId OrderId, string PaymentId, double Amount, DateTimeOffset CapturedAt)
        : OrderEvent;

    public record OrderPackageSent(OrderId OrderId, string Carrier, string TrackingNumber, DateTimeOffset SentAt)
        : OrderEvent;

    public record OrderPaymentDue(OrderId OrderId, string PaymentId, DateTimeOffset DueAt): OrderEvent;

    public record OrderPaymentFailed(OrderId OrderId, DateTimeOffset FailedAt, DateTimeOffset? DueAt): OrderEvent;

    public record OrderShipmentFailed(OrderId OrderId, CancellationReason Reason, DateTimeOffset FailedAt): OrderEvent;

    public record OrderPaymentRetried(OrderId OrderId, string PaymentId, double Amount, DateTimeOffset RetriedAt)
        : OrderEvent;

    public record OrderPaymentReleaseRequested(OrderId OrderId, string PaymentId, DateTimeOffset RequestedAt)
        : OrderEvent;

    public record OrderStockReleaseRequested(OrderId OrderId, string ShipmentId, DateTimeOffset RequestedAt)
        : OrderEvent;

    public record OrderClosedUnpaid(OrderId OrderId, DateTimeOffset ClosedAt): OrderEvent;

    public record OrderCompleted(OrderId OrderId, DateTimeOffset CompletedAt): OrderEvent;

    public record OrderCanceled(
        OrderId OrderId,
        string PaymentId,
        Order.PaymentStatus PaymentStatus,
        string? ShipmentId,
        Order.ShipmentStatus ShipmentStatus,
        CancellationReason Reason,
        DateTimeOffset CanceledAt
    ): OrderEvent;
}
