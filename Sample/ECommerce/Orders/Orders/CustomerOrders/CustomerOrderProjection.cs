using Marten.Events.Aggregation;
using Orders.Messaging;
using static Orders.Messaging.OrderEvent;

namespace Orders.CustomerOrders;

public class CustomerOrderProjection: SingleStreamProjection<CustomerOrderDocument, string>
{
    public CustomerOrderDocument Create(OrderPlaced placed) =>
        new(OrderFacade.MapToStreamId(placed.OrderId), placed.OrderId.Value, placed.CustomerId, placed.PlacedAt,
            placed.TotalPrice, Progress.AwaitingPayment, false, 0);

    public CustomerOrderDocument Apply(OrderPaymentAuthorized _, CustomerOrderDocument current) =>
        current with { Progress = current.Shipped ? Progress.Shipped : Progress.Processing };

    public CustomerOrderDocument Apply(OrderConfirmed _, CustomerOrderDocument current) =>
        current with { Progress = Progress.Processing, Shipped = false };

    public CustomerOrderDocument Apply(OrderPackageSent _, CustomerOrderDocument current) =>
        current with { Progress = Progress.Shipped, Shipped = true };

    public CustomerOrderDocument Apply(OrderPaymentFailed _, CustomerOrderDocument current) =>
        current with { Progress = Progress.PaymentFailed };

    public CustomerOrderDocument Apply(OrderPaymentRetried _, CustomerOrderDocument current) =>
        current with { Progress = Progress.AwaitingPayment };

    public CustomerOrderDocument Apply(OrderCompleted _, CustomerOrderDocument current) =>
        current with { Progress = Progress.Completed, Shipped = true };

    public CustomerOrderDocument Apply(OrderCanceled _, CustomerOrderDocument current) =>
        current with { Progress = Progress.Canceled };

    public CustomerOrderDocument Apply(OrderClosedUnpaid _, CustomerOrderDocument current) =>
        current with { Progress = Progress.ClosedUnpaid, Shipped = true };
}
