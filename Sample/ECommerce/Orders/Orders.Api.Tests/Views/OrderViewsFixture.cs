using Orders.Api.Tests.CustomerOrders;
using Orders.Messaging;
using static Orders.Messaging.OrderEvent;
using PricedProductItem = Orders.CustomerOrders.PricedProductItem;

namespace Orders.Api.Tests.Views;

public class OrderViewsFixture(OrdersStore store)
{
    public readonly Guid CustomerId = Guid.NewGuid();
    public readonly PricedProductItem[] ProductItems = [new(Guid.NewGuid(), 2, 50)];
    public readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    public string CartId => ShoppingCartId.Of(CustomerId, 1).Value;
    public OrderId OrderId => OrderId.DerivedFrom(CartId);
    public string PaymentId => Messaging.PaymentId.DerivedFrom(OrderId.Value).Value;
    public string RetriedPaymentId => Messaging.PaymentId.DerivedFrom(OrderId.Value, 2).Value;
    public string ShipmentId => $"urn:ecommerce:shipment:{OrderId.Tail}";

    public Task Placed() => Apply(new OrderPlaced(OrderId, CartId, CustomerId, ProductItems, 100, Now));

    public Task Authorized(string paymentId) => Apply(new OrderPaymentAuthorized(OrderId, paymentId, Now));

    public Task StockReserved() => Apply(new OrderStockReserved(OrderId, ShipmentId, Now));

    public Task Confirmed() => Apply(new OrderConfirmed(OrderId, PaymentId, ShipmentId, Now));

    public Task Sent(string trackingNumber = "1Z999AA10123456784") =>
        Apply(new OrderPackageSent(OrderId, "UPS", trackingNumber, Now));

    public Task Captured() => Apply(new OrderPaymentCaptured(OrderId, PaymentId, 100, Now));

    public Task PaymentFailed() => Apply(new OrderPaymentFailed(OrderId, Now, Now.AddDays(7)));

    public Task ShipmentFailed() =>
        Apply(new OrderShipmentFailed(OrderId, CancellationReason.ProductWasOutOfStock, Now));

    public Task Retried() => Apply(new OrderPaymentRetried(OrderId, RetriedPaymentId, 100, Now));

    public Task Completed() => Apply(new OrderCompleted(OrderId, Now));

    public Task ClosedUnpaid() => Apply(new OrderClosedUnpaid(OrderId, Now));

    public Task Canceled() =>
        Apply(new OrderCanceled(OrderId, PaymentId, Order.PaymentStatus.NotAuthorized, ShipmentId,
            Order.ShipmentStatus.Reserved, CancellationReason.Requested, Now));

    private Task Apply(OrderEvent @event) => store.Append(OrderFacade.MapToStreamId(OrderId), @event);
}
