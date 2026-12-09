using Orders.CustomerOrders;
using Orders.Messaging;
using static Orders.Messaging.OrderEvent;
using static Orders.OrderStatuses.OrderStatusDocument;

namespace Orders.OrderStatuses;

public static class OrderStatusProjection
{
    public static OrderStatusDocument? Evolve(OrderStatusDocument? current, object @event) =>
        (current, @event) switch
        {
            (null, OrderPlaced placed) =>
                Placed(OrderFacade.MapToStreamId(placed.OrderId), placed.OrderId.Value, placed.CustomerId,
                    placed.ProductItems, placed.TotalPrice, placed.PlacedAt,
                    PaymentId.DerivedFrom(placed.OrderId.Value).Value),
            (null, _) => null,
            (_, OrderPaymentAuthorized authorized) => current.WithPayment(PaymentStage.Authorized, authorized.PaymentId),
            (_, OrderStockReserved) => current.WithShipment(ShipmentStage.Reserved),
            (_, OrderConfirmed) => current.Confirmed(),
            (_, OrderPackageSent sent) => current.Sent(sent.Carrier, sent.TrackingNumber),
            (_, OrderPaymentCaptured) => current.WithPayment(PaymentStage.Captured),
            (_, OrderPaymentFailed) => current.WithPayment(PaymentStage.Failed),
            (_, OrderShipmentFailed) => current.WithShipment(ShipmentStage.Failed),
            (_, OrderPaymentRetried retried) => current.WithPayment(PaymentStage.Pending, retried.PaymentId),
            (_, OrderCompleted) => current.Ended(Progress.Completed),
            (_, OrderCanceled) => current.Ended(Progress.Canceled),
            (_, OrderClosedUnpaid) => current.Ended(Progress.ClosedUnpaid),
            _ => current
        };
}
