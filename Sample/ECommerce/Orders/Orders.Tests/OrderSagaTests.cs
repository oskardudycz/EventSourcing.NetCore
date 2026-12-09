using System.Collections.Concurrent;
using System.Text.Json;
using Core.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Orders.CustomerOrders;
using Orders.Messaging;
using Shouldly;
using static Orders.Messaging.OrderEvent;

namespace Orders.Tests;

public class OrderSagaTests: IAsyncDisposable
{

    private readonly string cartId = $"urn:ecommerce:cart:{Guid.NewGuid()}";
    private readonly OrderId orderId;
    private readonly string paymentId;
    private readonly string shipmentId;
    private readonly Guid customerId = Guid.NewGuid();
    private readonly Guid productId = Guid.NewGuid();
    private readonly double totalPrice = 25;
    private readonly string carrier = "DHL";
    private readonly string trackingNumber = "JD014600006281234567";
    private readonly DateTimeOffset now = DateTimeOffset.Now;
    private readonly PricedProductItem[] orderItems;

    private readonly ConcurrentQueue<(string Channel, object Message)> sent = new();
    private readonly ServiceProvider messaging;
    private readonly OrderSaga saga;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    public OrderSagaTests()
    {
        orderId = OrderId.DerivedFrom(cartId);
        paymentId = PaymentId.DerivedFrom(orderId.Value).Value;
        shipmentId = $"urn:ecommerce:shipment:{orderId.Tail}";
        orderItems = [new PricedProductItem(productId, 2, 12.5)];

        messaging = new ServiceCollection()
            .AddOrdersMessaging()
            .AddMessageHandler<PlaceOrder>(Catch<PlaceOrder>(OrdersMessaging.Internal))
            .AddMessageHandler<RecordOrderPaymentAuthorization>(Catch<RecordOrderPaymentAuthorization>(OrdersMessaging.Internal))
            .AddMessageHandler<RecordOrderStockReservation>(Catch<RecordOrderStockReservation>(OrdersMessaging.Internal))
            .AddMessageHandler<RecordOrderPackageSent>(Catch<RecordOrderPackageSent>(OrdersMessaging.Internal))
            .AddMessageHandler<RecordOrderPaymentCapture>(Catch<RecordOrderPaymentCapture>(OrdersMessaging.Internal))
            .AddMessageHandler<RecordOrderPaymentFailure>(Catch<RecordOrderPaymentFailure>(OrdersMessaging.Internal))
            .AddMessageHandler<RecordOrderShipmentFailure>(Catch<RecordOrderShipmentFailure>(OrdersMessaging.Internal))
            .AddMessageHandler<AuthorizePayment>(Catch<AuthorizePayment>(OrdersMessaging.PaymentsRequests))
            .AddMessageHandler<CapturePayment>(Catch<CapturePayment>(OrdersMessaging.PaymentsRequests))
            .AddMessageHandler<CancelPayment>(Catch<CancelPayment>(OrdersMessaging.PaymentsRequests))
            .AddMessageHandler<ReserveStock>(Catch<ReserveStock>(OrdersMessaging.ShipmentsRequests))
            .AddMessageHandler<RequestFulfillment>(Catch<RequestFulfillment>(OrdersMessaging.ShipmentsRequests))
            .AddMessageHandler<ReleaseStock>(Catch<ReleaseStock>(OrdersMessaging.ShipmentsRequests))
            .AddMessageBus(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Messaging:Bus"] = "in-memory" })
                .Build())
            .BuildServiceProvider();
        saga = new OrderSaga(messaging.GetRequiredService<IMessageBus>());
    }

    [Fact]
    public async Task ACheckedOutCartStartsAnOrderWhoseIdIsDerivedFromTheCart()
    {
        await saga.Handle(new ShoppingCartCheckedOut(cartId, customerId, CartItems(), totalPrice, now), ct);

        ShouldHaveSent((OrdersMessaging.Internal,
            new PlaceOrder(orderId.Value, cartId, customerId, orderItems, totalPrice, null)));
    }

    [Fact]
    public async Task APlacedOrderTakesBothHoldsTogether()
    {
        await saga.Handle(OrderPlaced(), ct);

        ShouldHaveSent(
            (OrdersMessaging.PaymentsRequests, new AuthorizePayment(paymentId, orderId.Value, totalPrice, null, null)),
            (OrdersMessaging.ShipmentsRequests, new ReserveStock(orderId.Value, ShipmentItems(), null, null)));
    }

    [Fact]
    public async Task AnAuthorizedPaymentIsRecordedAgainstTheOrderTheReferenceNames()
    {
        await saga.Handle(new PaymentAuthorized(orderId.Value, paymentId, now), ct);

        ShouldHaveSent((OrdersMessaging.Internal, new RecordOrderPaymentAuthorization(orderId.Value, paymentId, now)));
    }

    [Fact]
    public async Task ReservedStockIsRecordedAgainstTheOrder()
    {
        await saga.Handle(new StockReserved(shipmentId, orderId.Value, now), ct);

        ShouldHaveSent((OrdersMessaging.Internal, new RecordOrderStockReservation(orderId.Value, shipmentId, now)));
    }

    [Fact]
    public async Task HandlingTheSameEventTwiceSendsTwoIdenticalCommands()
    {
        await saga.Handle(OrderPlaced(), ct);
        await saga.Handle(OrderPlaced(), ct);

        var authorizePayment = (OrdersMessaging.PaymentsRequests,
            (object)new AuthorizePayment(paymentId, orderId.Value, totalPrice, null, null));
        var reserveStock = (OrdersMessaging.ShipmentsRequests,
            (object)new ReserveStock(orderId.Value, ShipmentItems(), null, null));

        ShouldHaveSent(authorizePayment, reserveStock, authorizePayment, reserveStock);
    }

    [Fact]
    public async Task AConfirmedOrderSendsThePackageBeforeAnyMoneyMoves()
    {
        await saga.Handle(new OrderConfirmed(orderId, paymentId, shipmentId, now), ct);

        ShouldHaveSent((OrdersMessaging.ShipmentsRequests, new RequestFulfillment(shipmentId, null)));
    }

    [Fact]
    public async Task ASentPackageIsRecordedAgainstTheOrder()
    {
        await saga.Handle(new PackageWasSent(shipmentId, orderId.Value, carrier, trackingNumber, now), ct);

        ShouldHaveSent((OrdersMessaging.Internal,
            new RecordOrderPackageSent(orderId.Value, carrier, trackingNumber, now)));
    }

    [Fact]
    public async Task TheOrdersPaymentDueEventIsWhatCapturesThePayment()
    {
        await saga.Handle(new OrderPaymentDue(orderId, paymentId, now), ct);

        ShouldHaveSent((OrdersMessaging.PaymentsRequests, new CapturePayment(paymentId, null)));
    }

    [Fact]
    public async Task ACapturedPaymentIsRecordedAgainstTheOrder()
    {
        await saga.Handle(new PaymentCaptured(orderId.Value, paymentId, now), ct);

        ShouldHaveSent((OrdersMessaging.Internal, new RecordOrderPaymentCapture(orderId.Value, paymentId, now)));
    }

    [Fact]
    public async Task AFailedPaymentIsRecordedRatherThanCancellingTheOrderDirectly()
    {
        await saga.Handle(new PaymentFailed(orderId.Value, paymentId, now), ct);

        ShouldHaveSent((OrdersMessaging.Internal, new RecordOrderPaymentFailure(orderId.Value, paymentId, now, null)));
    }

    [Fact]
    public async Task APaymentFailurePassesThePaymentIdOfTheRetriedPayment()
    {
        var retriedPaymentId = PaymentId.DerivedFrom(orderId.Value, 2).Value;

        await saga.Handle(new PaymentFailed(orderId.Value, retriedPaymentId, now), ct);

        ShouldHaveSent((OrdersMessaging.Internal,
            new RecordOrderPaymentFailure(orderId.Value, retriedPaymentId, now, null)));
    }

    [Fact]
    public async Task AnOutOfStockProductIsRecordedRatherThanCancellingTheOrderDirectly()
    {
        await saga.Handle(new ShipmentFailed(shipmentId, orderId.Value,
            ShipmentFailed.FailureReason.ProductsOutOfStock, now), ct);

        ShouldHaveSent((OrdersMessaging.Internal,
            new RecordOrderShipmentFailure(orderId.Value, CancellationReason.ProductWasOutOfStock, now)));
    }

    [Fact]
    public async Task ARejectedFulfillmentIsRecordedAsCouldNotShip()
    {
        await saga.Handle(new ShipmentFailed(shipmentId, orderId.Value,
            ShipmentFailed.FailureReason.FulfillmentRejected, now), ct);

        ShouldHaveSent((OrdersMessaging.Internal,
            new RecordOrderShipmentFailure(orderId.Value, CancellationReason.CouldNotShip, now)));
    }

    [Fact]
    public async Task ARetriedPaymentAsksForTheNewPaymentToBeAuthorized()
    {
        var retriedPaymentId = PaymentId.DerivedFrom(orderId.Value, 2).Value;

        await saga.Handle(new OrderPaymentRetried(orderId, retriedPaymentId, totalPrice, now), ct);

        ShouldHaveSent((OrdersMessaging.PaymentsRequests,
            new AuthorizePayment(retriedPaymentId, orderId.Value, totalPrice, null, null)));
    }

    [Fact]
    public async Task ACanceledOrderWithAnAuthorizedHoldCancelsItAndReleasesTheStock()
    {
        await saga.Handle(OrderCanceled(Order.PaymentStatus.Authorized, Order.ShipmentStatus.Reserved), ct);

        ShouldHaveSent(
            (OrdersMessaging.PaymentsRequests, new CancelPayment(paymentId, null)),
            (OrdersMessaging.ShipmentsRequests, new ReleaseStock(shipmentId, null)));
    }

    [Fact]
    public async Task ACanceledOrderWithOnlyTheCardHeldCancelsThatHold()
    {
        await saga.Handle(OrderCanceled(Order.PaymentStatus.Authorized, Order.ShipmentStatus.NotReserved), ct);

        ShouldHaveSent((OrdersMessaging.PaymentsRequests, new CancelPayment(paymentId, null)));
    }

    [Fact]
    public async Task ACanceledOrderThatTookNoHoldsUndoesNothing()
    {
        await saga.Handle(OrderCanceled(Order.PaymentStatus.NotAuthorized, Order.ShipmentStatus.NotReserved), ct);

        sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task APaymentTheCanceledOrderAsksToReleaseIsCanceled()
    {
        await saga.Handle(new OrderPaymentReleaseRequested(orderId, paymentId, now), ct);

        ShouldHaveSent((OrdersMessaging.PaymentsRequests, new CancelPayment(paymentId, null)));
    }

    [Fact]
    public async Task StockTheCanceledOrderAsksToReleaseIsReleased()
    {
        await saga.Handle(new OrderStockReleaseRequested(orderId, shipmentId, now), ct);

        ShouldHaveSent((OrdersMessaging.ShipmentsRequests, new ReleaseStock(shipmentId, null)));
    }

    public ValueTask DisposeAsync() => messaging.DisposeAsync();

    private Func<TMessage, CancellationToken, Task> Catch<TMessage>(string channel) =>
        (message, _) =>
        {
            sent.Enqueue((channel, message!));
            return Task.CompletedTask;
        };

    private void ShouldHaveSent(params (string Channel, object Message)[] expected) =>
        sent.Select(Described).ToArray().ShouldBe(expected.Select(Described).ToArray());

    private static string Described((string Channel, object Message) sent) =>
        $"{sent.Channel} {sent.Message.GetType().Name} {JsonSerializer.Serialize(sent.Message, sent.Message.GetType())}";

    private OrderPlaced OrderPlaced() =>
        new(orderId, cartId, customerId, orderItems, totalPrice, now);

    private OrderCanceled OrderCanceled(Order.PaymentStatus paymentStatus, Order.ShipmentStatus shipmentStatus) =>
        new(orderId, paymentId, paymentStatus, shipmentId, shipmentStatus, CancellationReason.Requested, now);

    private ProductItem[] ShipmentItems() => [new ProductItem(productId, 2)];

    private ShoppingCartCheckedOut.PricedProductItem[] CartItems() =>
        [new ShoppingCartCheckedOut.PricedProductItem(new ShoppingCartCheckedOut.ProductItem(productId, 2), 12.5)];
}
