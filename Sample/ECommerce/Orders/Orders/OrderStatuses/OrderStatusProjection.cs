using Marten.Events.Aggregation;
using Orders.CustomerOrders;
using Orders.Messaging;
using static Orders.Messaging.OrderEvent;
using static Orders.OrderStatuses.OrderStatusDocument;

namespace Orders.OrderStatuses;

public class OrderStatusProjection: SingleStreamProjection<OrderStatusDocument, string>
{
    public OrderStatusDocument Create(OrderPlaced placed) =>
        Placed(OrderFacade.MapToStreamId(placed.OrderId), placed.OrderId.Value, placed.CustomerId,
            placed.ProductItems, placed.TotalPrice, placed.PlacedAt, PaymentId.DerivedFrom(placed.OrderId.Value).Value);

    public OrderStatusDocument Apply(OrderPaymentAuthorized authorized, OrderStatusDocument current) =>
        current.WithPayment(PaymentStage.Authorized, authorized.PaymentId);

    public OrderStatusDocument Apply(OrderStockReserved _, OrderStatusDocument current) =>
        current.WithShipment(ShipmentStage.Reserved);

    public OrderStatusDocument Apply(OrderConfirmed _, OrderStatusDocument current) =>
        current.Confirmed();

    public OrderStatusDocument Apply(OrderPackageSent sent, OrderStatusDocument current) =>
        current.Sent(sent.Carrier, sent.TrackingNumber);

    public OrderStatusDocument Apply(OrderPaymentCaptured _, OrderStatusDocument current) =>
        current.WithPayment(PaymentStage.Captured);

    public OrderStatusDocument Apply(OrderPaymentFailed _, OrderStatusDocument current) =>
        current.WithPayment(PaymentStage.Failed);

    public OrderStatusDocument Apply(OrderShipmentFailed _, OrderStatusDocument current) =>
        current.WithShipment(ShipmentStage.Failed);

    public OrderStatusDocument Apply(OrderPaymentRetried retried, OrderStatusDocument current) =>
        current.WithPayment(PaymentStage.Pending, retried.PaymentId);

    public OrderStatusDocument Apply(OrderCompleted _, OrderStatusDocument current) =>
        current.Ended(Progress.Completed);

    public OrderStatusDocument Apply(OrderCanceled _, OrderStatusDocument current) =>
        current.Ended(Progress.Canceled);

    public OrderStatusDocument Apply(OrderClosedUnpaid _, OrderStatusDocument current) =>
        current.Ended(Progress.ClosedUnpaid);
}
