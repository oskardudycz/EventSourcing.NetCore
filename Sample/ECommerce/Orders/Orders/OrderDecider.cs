using Orders.Messaging;
using static Orders.Messaging.OrderEvent;
using static Orders.Order;

namespace Orders;

public static class OrderDecider
{
    private static readonly OrderEvent[] NoEvents = [];

    public static OrderEvent[] Decide(object command, Order state) =>
        command switch
        {
            PlaceOrder place => Place(place, state),
            RecordOrderPaymentAuthorization authorization => RecordPaymentAuthorization(authorization, state),
            RecordOrderStockReservation reservation => RecordStockReservation(reservation, state),
            RecordOrderPackageSent packageSent => RecordPackageSent(packageSent, state),
            RecordOrderPaymentCapture capture => RecordPaymentCapture(capture, state),
            RecordOrderPaymentFailure failure => RecordPaymentFailure(failure, state),
            RecordOrderShipmentFailure failure => RecordShipmentFailure(failure, state),
            RetryOrderPayment retry => RetryPayment(retry, state),
            CloseUnpaidOrder close => CloseUnpaid(close, state),
            CancelOrder cancel => Cancel(cancel, state),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, null)
        };

    public static OrderEvent[] Place(PlaceOrder command, Order state)
    {
        if (state.Status != null)
            return NoEvents;

        return
        [
            new OrderPlaced(
                new OrderId(command.OrderId),
                command.CartId,
                command.CustomerId,
                command.ProductItems,
                command.TotalPrice,
                command.Now.GetValueOrDefault())
        ];
    }

    public static OrderEvent[] RecordPaymentAuthorization(RecordOrderPaymentAuthorization command, Order state)
    {
        var authorized = new OrderPaymentAuthorized(state.OrderId!, command.PaymentId, command.AuthorizedAt);

        if (state.Status == OrderStatus.Opened && state.Payment == PaymentProgress.Pending)
            return WithProgress(state, command.AuthorizedAt, authorized);

        if (command.PaymentId != state.PaymentId)
            return NoEvents;

        if (state.Status == OrderStatus.Canceled && state.Payment != PaymentProgress.Authorized)
            return [new OrderPaymentReleaseRequested(state.OrderId!, command.PaymentId, command.AuthorizedAt)];

        if (state.Payment != PaymentProgress.Retrying)
            return NoEvents;

        if (state.Status == OrderStatus.Opened)
            return WithProgress(state, command.AuthorizedAt, authorized);

        if (state.Status is OrderStatus.Confirmed or OrderStatus.ClosedUnpaid)
            return [authorized, new OrderPaymentDue(state.OrderId!, command.PaymentId, command.AuthorizedAt)];

        return NoEvents;
    }

    public static OrderEvent[] RecordStockReservation(RecordOrderStockReservation command, Order state)
    {
        if (state.Status == OrderStatus.Canceled && state.Shipment == ShipmentProgress.Pending)
            return [new OrderStockReleaseRequested(state.OrderId!, command.ShipmentId, command.ReservedAt)];

        if (state.Status != OrderStatus.Opened || state.Shipment != ShipmentProgress.Pending)
            return NoEvents;

        return WithProgress(
            state,
            command.ReservedAt,
            new OrderStockReserved(state.OrderId!, command.ShipmentId, command.ReservedAt));
    }

    public static OrderEvent[] RecordPackageSent(RecordOrderPackageSent command, Order state)
    {
        if (state.Status != OrderStatus.Confirmed
            || state.Payment != PaymentProgress.Authorized
            || state.Shipment != ShipmentProgress.Reserved)
            return NoEvents;

        return
        [
            new OrderPackageSent(state.OrderId!, command.Carrier, command.TrackingNumber, command.SentAt),
            new OrderPaymentDue(state.OrderId!, state.PaymentId!, command.SentAt)
        ];
    }

    public static OrderEvent[] RecordPaymentCapture(RecordOrderPaymentCapture command, Order state)
    {
        if (state.Status != OrderStatus.Confirmed && state.Status != OrderStatus.ClosedUnpaid
            || state.Payment != PaymentProgress.Authorized
            || !state.HasShipped
            || command.PaymentId != state.PaymentId)
            return NoEvents;

        return WithProgress(
            state,
            command.CapturedAt,
            new OrderPaymentCaptured(state.OrderId!, state.PaymentId!, state.TotalPrice, command.CapturedAt));
    }

    public static OrderEvent[] RecordPaymentFailure(RecordOrderPaymentFailure command, Order state)
    {
        if (!state.IsOpen
            || state.Payment == PaymentProgress.Captured
            || state.Payment == PaymentProgress.Failed
            || command.PaymentId != state.PaymentId)
            return NoEvents;

        var dueAt = state.DueAt ?? command.DueAt;

        return WithProgress(state, command.FailedAt, new OrderPaymentFailed(state.OrderId!, command.FailedAt, dueAt));
    }

    public static OrderEvent[] RecordShipmentFailure(RecordOrderShipmentFailure command, Order state)
    {
        if (!state.IsOpen
            || state.Shipment != ShipmentProgress.Pending && state.Shipment != ShipmentProgress.Reserved)
            return NoEvents;

        return WithProgress(
            state,
            command.FailedAt,
            new OrderShipmentFailed(state.OrderId!, command.Reason, command.FailedAt));
    }

    public static OrderEvent[] RetryPayment(RetryOrderPayment command, Order state)
    {
        if (!state.CanStillBePaid || state.Payment != PaymentProgress.Failed)
            return NoEvents;

        var nextPaymentId = Messaging.PaymentId.DerivedFrom(state.OrderId!.Value, state.PaymentAttempts + 1).Value;

        return
        [
            new OrderPaymentRetried(state.OrderId, nextPaymentId, state.TotalPrice, command.Now.GetValueOrDefault())
        ];
    }

    public static OrderEvent[] CloseUnpaid(CloseUnpaidOrder command, Order state)
    {
        var closedAt = command.Now.GetValueOrDefault();

        if (state.Payment != PaymentProgress.Failed && state.Payment != PaymentProgress.Retrying
            || closedAt < state.DueAt)
            return NoEvents;

        if (state.Status == OrderStatus.Opened)
            return [Canceled(state, CancellationReason.PaymentFailed, closedAt)];

        if (state.Status == OrderStatus.Confirmed && state.HasShipped)
            return [new OrderClosedUnpaid(state.OrderId!, closedAt)];

        return NoEvents;
    }

    public static OrderEvent[] Cancel(CancelOrder command, Order state)
    {
        if (state.Status != OrderStatus.Opened)
            return NoEvents;

        return [Canceled(state, command.CancellationReason, command.Now.GetValueOrDefault())];
    }

    private static OrderEvent[] WithProgress(Order state, DateTimeOffset at, OrderEvent @event)
    {
        var next = Progress(Evolve(state, @event), at);

        return next != null ? [@event, next] : [@event];
    }

    private static OrderEvent? Progress(Order state, DateTimeOffset at)
    {
        if (state.Shipment is ShipmentProgress.Failed or ShipmentProgress.Rejected)
        {
            if (state.Payment is PaymentProgress.Pending or PaymentProgress.Retrying)
                return null;

            var reason = state.Payment == PaymentProgress.Failed
                ? CancellationReason.PaymentFailed
                : state.ShipmentFailureReason!.Value;

            return Canceled(state, reason, at);
        }

        if (state.Payment == PaymentProgress.Failed)
        {
            if (state.Status == OrderStatus.Confirmed && !state.HasShipped)
                return Canceled(state, CancellationReason.PaymentFailed, at);

            return null;
        }

        if (state.Status == OrderStatus.Opened
            && state.Payment == PaymentProgress.Authorized
            && state.Shipment == ShipmentProgress.Reserved)
            return new OrderConfirmed(state.OrderId!, state.PaymentId!, state.ShipmentId!, at);

        if (state.Status is OrderStatus.Confirmed or OrderStatus.ClosedUnpaid
            && state.Payment == PaymentProgress.Captured
            && state.Shipment == ShipmentProgress.Sent)
            return new OrderCompleted(state.OrderId!, at);

        return null;
    }

    private static OrderCanceled Canceled(Order state, CancellationReason reason, DateTimeOffset at) =>
        new(
            state.OrderId!,
            state.PaymentId!,
            state.Payment == PaymentProgress.Authorized ? Order.PaymentStatus.Authorized : Order.PaymentStatus.NotAuthorized,
            state.ShipmentId,
            state.Shipment is ShipmentProgress.Reserved or ShipmentProgress.Rejected
                ? Order.ShipmentStatus.Reserved
                : Order.ShipmentStatus.NotReserved,
            reason,
            at);
}
