using Core.Events;
using Core.Messaging;
using Orders.CustomerOrders;
using Orders.Messaging;
using static Orders.Messaging.OrderEvent;

namespace Orders;

public class OrderSaga(IMessageBus messageBus):
    IEventHandler<ShoppingCartCheckedOut>,
    IEventHandler<OrderPlaced>,
    IEventHandler<PaymentAuthorized>,
    IEventHandler<StockReserved>,
    IEventHandler<OrderConfirmed>,
    IEventHandler<PackageWasSent>,
    IEventHandler<OrderPaymentDue>,
    IEventHandler<PaymentCaptured>,
    IEventHandler<PaymentFailed>,
    IEventHandler<ShipmentFailed>,
    IEventHandler<OrderPaymentRetried>,
    IEventHandler<OrderCanceled>,
    IEventHandler<OrderPaymentReleaseRequested>,
    IEventHandler<OrderStockReleaseRequested>
{
    public Task Handle(ShoppingCartCheckedOut @event, CancellationToken ct) =>
        messageBus.Publish(
        [
            new PlaceOrder(
                OrderId.DerivedFrom(@event.CartId).Value,
                @event.CartId,
                @event.CustomerId,
                @event.ProductItems
                    .Select(item => new PricedProductItem(item.ProductItem.ProductId, item.ProductItem.Quantity,
                        item.UnitPrice))
                    .ToArray(),
                @event.TotalPrice,
                null)
        ], ct);

    public Task Handle(OrderPlaced @event, CancellationToken ct)
    {
        var referenceId = @event.OrderId.Value;

        return messageBus.Publish(
        [
            new AuthorizePayment(PaymentId.DerivedFrom(referenceId).Value, referenceId, @event.TotalPrice, null, null),
            new ReserveStock(
                referenceId,
                @event.ProductItems.Select(item => new ProductItem(item.ProductId, item.Quantity)).ToArray(),
                null,
                null)
        ], ct);
    }

    public Task Handle(PaymentAuthorized @event, CancellationToken ct) =>
        ForAnOrder(@event.ReferenceId, orderId => new RecordOrderPaymentAuthorization(
            orderId.Value, @event.PaymentId, @event.AuthorizedAt), ct);

    public Task Handle(StockReserved @event, CancellationToken ct) =>
        ForAnOrder(@event.ReferenceId, orderId => new RecordOrderStockReservation(
            orderId.Value, @event.ShipmentId, @event.ReservedAt), ct);

    public Task Handle(OrderConfirmed @event, CancellationToken ct) =>
        messageBus.Publish([new RequestFulfillment(@event.ShipmentId, null)], ct);

    public Task Handle(PackageWasSent @event, CancellationToken ct) =>
        ForAnOrder(@event.ReferenceId, orderId => new RecordOrderPackageSent(
            orderId.Value, @event.Carrier, @event.TrackingNumber, @event.SentAt), ct);

    public Task Handle(OrderPaymentDue @event, CancellationToken ct) =>
        messageBus.Publish([new CapturePayment(@event.PaymentId, null)], ct);

    public Task Handle(PaymentCaptured @event, CancellationToken ct) =>
        ForAnOrder(@event.ReferenceId, orderId => new RecordOrderPaymentCapture(
            orderId.Value, @event.PaymentId, @event.CapturedAt), ct);

    public Task Handle(PaymentFailed @event, CancellationToken ct) =>
        ForAnOrder(@event.ReferenceId, orderId => new RecordOrderPaymentFailure(
            orderId.Value, @event.PaymentId, @event.FailedAt, null), ct);

    public Task Handle(ShipmentFailed @event, CancellationToken ct)
    {
        var reason = @event.Reason switch
        {
            ShipmentFailed.FailureReason.ProductsOutOfStock => CancellationReason.ProductWasOutOfStock,
            ShipmentFailed.FailureReason.FulfillmentRejected => CancellationReason.CouldNotShip,
            _ => throw new ArgumentOutOfRangeException(nameof(@event), @event.Reason, null)
        };

        return ForAnOrder(@event.ReferenceId, orderId => new RecordOrderShipmentFailure(
            orderId.Value, reason, @event.FailedAt), ct);
    }

    public Task Handle(OrderPaymentRetried @event, CancellationToken ct) =>
        messageBus.Publish([new AuthorizePayment(@event.PaymentId, @event.OrderId.Value, @event.Amount, null, null)],
            ct);

    public Task Handle(OrderCanceled @event, CancellationToken ct)
    {
        var compensations = new List<object>();
        if (@event.PaymentStatus == Order.PaymentStatus.Authorized)
            compensations.Add(new CancelPayment(@event.PaymentId, null));
        if (@event.ShipmentStatus == Order.ShipmentStatus.Reserved)
            compensations.Add(new ReleaseStock(@event.ShipmentId!, null));

        return messageBus.Publish(compensations, ct);
    }

    public Task Handle(OrderPaymentReleaseRequested @event, CancellationToken ct) =>
        messageBus.Publish([new CancelPayment(@event.PaymentId, null)], ct);

    public Task Handle(OrderStockReleaseRequested @event, CancellationToken ct) =>
        messageBus.Publish([new ReleaseStock(@event.ShipmentId, null)], ct);

    private Task ForAnOrder(string referenceId, Func<OrderId, object> command, CancellationToken ct) =>
        messageBus.Publish([command(new OrderId(referenceId))], ct);
}
