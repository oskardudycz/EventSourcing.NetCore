using Orders.CustomerOrders;

namespace Orders.OrderStatuses;

public record OrderStatusDocument(
    string Id,
    string OrderId,
    Guid CustomerId,
    PricedProductItem[] ProductItems,
    double TotalPrice,
    DateTimeOffset PlacedAt,
    string PaymentId,
    string? Carrier,
    string? TrackingNumber,
    Progress Progress,
    OrderStatusDocument.OrderStage Stage,
    OrderStatusDocument.PaymentStage Payment,
    OrderStatusDocument.ShipmentStage Shipment,
    long Version
)
{
    public enum OrderStage
    {
        Opened,
        Confirmed,
        Ended
    }

    public enum PaymentStage
    {
        Pending,
        Authorized,
        Captured,
        Failed
    }

    public enum ShipmentStage
    {
        Pending,
        Reserved,
        Sent,
        Failed
    }

    public static OrderStatusDocument Placed(
        string id,
        string orderId,
        Guid customerId,
        PricedProductItem[] productItems,
        double totalPrice,
        DateTimeOffset placedAt,
        string paymentId
    ) =>
        new(
            id,
            orderId,
            customerId,
            productItems,
            totalPrice,
            placedAt,
            paymentId,
            null,
            null,
            Progress.AwaitingPayment,
            OrderStage.Opened,
            PaymentStage.Pending,
            ShipmentStage.Pending,
            0);

    public OrderStatusDocument WithPayment(PaymentStage payment, string paymentId) =>
        (this with { Payment = payment, PaymentId = paymentId }).Refreshed();

    public OrderStatusDocument WithPayment(PaymentStage payment) => WithPayment(payment, PaymentId);

    public OrderStatusDocument WithShipment(ShipmentStage shipment) => (this with { Shipment = shipment }).Refreshed();

    public OrderStatusDocument Sent(string carrier, string trackingNumber) =>
        (this with { Carrier = carrier, TrackingNumber = trackingNumber }).WithShipment(ShipmentStage.Sent);

    public OrderStatusDocument Confirmed() => (this with { Stage = OrderStage.Confirmed }).Refreshed();

    public OrderStatusDocument Ended(Progress progress) => this with { Stage = OrderStage.Ended, Progress = progress };

    public IReadOnlyList<OrderAction> Actions
    {
        get
        {
            var actions = new List<OrderAction>();
            var canStillBePaid = (Stage == OrderStage.Opened || Stage == OrderStage.Confirmed && Shipment == ShipmentStage.Sent)
                                 && Shipment != ShipmentStage.Failed;

            if (canStillBePaid && Payment == PaymentStage.Pending)
                actions.Add(OrderAction.PayNow);
            if (canStillBePaid && Payment == PaymentStage.Failed)
                actions.Add(OrderAction.RetryPayment);
            if (Stage == OrderStage.Opened)
                actions.Add(OrderAction.CancelOrder);

            return actions;
        }
    }

    public CustomerOrders.OrderStatus ToResponse() =>
        new(OrderId, CustomerId, ProductItems, TotalPrice, PlacedAt, PaymentId, Carrier, TrackingNumber, Progress,
            Version, Actions);

    private OrderStatusDocument Refreshed()
    {
        if (Stage == OrderStage.Ended)
            return this;

        var progress =
            Payment == PaymentStage.Failed ? Progress.PaymentFailed
            : Shipment == ShipmentStage.Failed ? Progress.OutOfStock
            : Shipment == ShipmentStage.Sent ? Progress.Shipped
            : Stage == OrderStage.Confirmed || Payment is PaymentStage.Authorized or PaymentStage.Captured
                ? Progress.Processing
            : Progress.AwaitingPayment;

        return this with { Progress = progress };
    }
}
