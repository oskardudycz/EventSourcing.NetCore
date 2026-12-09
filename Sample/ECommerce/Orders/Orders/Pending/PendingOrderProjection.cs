using Marten.Events.Aggregation;
using Orders.Messaging;
using static Orders.Messaging.OrderEvent;

namespace Orders.Pending;

public class PendingOrderProjection: SingleStreamProjection<PendingOrder, string>
{
    public PendingOrder Create(OrderPlaced placed) =>
        new(OrderFacade.MapToStreamId(placed.OrderId), placed.OrderId.Value);

    public bool ShouldDelete(OrderCompleted _) => true;

    public bool ShouldDelete(OrderClosedUnpaid _) => true;

    public bool ShouldDelete(OrderCanceled _) => true;
}
