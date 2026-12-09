using Marten.Events.Aggregation;
using Orders.Messaging;
using static Orders.Messaging.OrderEvent;

namespace Orders.Unpaid;

public class OrderAwaitingPaymentProjection: SingleStreamProjection<OrderAwaitingPayment, string>
{
    public OrderAwaitingPayment Create(OrderPaymentFailed failed) =>
        new(OrderFacade.MapToStreamId(failed.OrderId), failed.OrderId.Value, failed.DueAt);

    public OrderAwaitingPayment Apply(OrderPaymentFailed failed, OrderAwaitingPayment current) =>
        current with { DueAt = failed.DueAt };

    public bool ShouldDelete(OrderCompleted _) => true;

    public bool ShouldDelete(OrderClosedUnpaid _) => true;

    public bool ShouldDelete(OrderCanceled _) => true;
}
