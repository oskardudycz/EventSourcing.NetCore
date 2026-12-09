using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Core.Messaging;
using Orders.CustomerOrders;
using Orders.Messaging;
using Shouldly;
using static Orders.Messaging.OrderEvent;

namespace Orders.Tests;

public class OrderContractTests
{
    private static readonly Guid CustomerId = Uuid(1);
    private static readonly string CartId = $"urn:ecommerce:cart:{CustomerId}-1";
    private static readonly OrderId OrderId = OrderId.Of(Uuid(2));
    private static readonly string PaymentId = $"urn:ecommerce:payment:{Uuid(3)}";
    private static readonly string ShipmentId = $"urn:ecommerce:shipment:{Uuid(4)}";
    private static readonly PricedProductItem[] ProductItems = [new(Uuid(5), 2, 64.995)];
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-01-01T12:00:00Z", CultureInfo.InvariantCulture);

    public static TheoryData<string, object> StoredEvents() => Examples(
        new OrderPlaced(OrderId, CartId, CustomerId, ProductItems, 129.99, At),
        new OrderPaymentAuthorized(OrderId, PaymentId, At),
        new OrderStockReserved(OrderId, ShipmentId, At),
        new OrderConfirmed(OrderId, PaymentId, ShipmentId, At),
        new OrderPaymentCaptured(OrderId, PaymentId, 129.99, At),
        new OrderPackageSent(OrderId, "DHL", "TRACK-1", At),
        new OrderPaymentDue(OrderId, PaymentId, At.AddDays(14)),
        new OrderPaymentFailed(OrderId, At, At.AddDays(14)),
        new OrderShipmentFailed(OrderId, CancellationReason.ProductWasOutOfStock, At),
        new OrderPaymentRetried(OrderId, PaymentId, 129.99, At),
        new OrderPaymentReleaseRequested(OrderId, PaymentId, At),
        new OrderStockReleaseRequested(OrderId, ShipmentId, At),
        new OrderClosedUnpaid(OrderId, At),
        new OrderCompleted(OrderId, At),
        new OrderCanceled(
            OrderId,
            PaymentId,
            Order.PaymentStatus.Authorized,
            ShipmentId,
            Order.ShipmentStatus.Reserved,
            CancellationReason.Requested,
            At)
    );

    public static TheoryData<string, object> StoredEventsWithRequiredData() => Examples(
        new OrderCanceled(
            OrderId,
            PaymentId,
            Order.PaymentStatus.NotAuthorized,
            null,
            Order.ShipmentStatus.NotReserved,
            CancellationReason.Requested,
            At)
    );

    public static TheoryData<string, object> CommandsOnTheBus() => Examples(
        new PlaceOrder(OrderId.Value, CartId, CustomerId, ProductItems, 129.99, At),
        new RecordOrderPaymentAuthorization(OrderId.Value, PaymentId, At),
        new RecordOrderStockReservation(OrderId.Value, ShipmentId, At),
        new RecordOrderPackageSent(OrderId.Value, "DHL", "TRACK-1", At),
        new RecordOrderPaymentCapture(OrderId.Value, PaymentId, At),
        new RecordOrderPaymentFailure(OrderId.Value, PaymentId, At, At.AddDays(14)),
        new RecordOrderShipmentFailure(OrderId.Value, CancellationReason.ProductWasOutOfStock, At),
        new CloseUnpaidOrder(OrderId.Value, At)
    );

    public static TheoryData<string, object> CommandsOnTheBusWithRequiredData() => Examples(
        new PlaceOrder(OrderId.Value, CartId, CustomerId, ProductItems, 129.99, null),
        new RecordOrderPaymentFailure(OrderId.Value, PaymentId, At, null),
        new CloseUnpaidOrder(OrderId.Value, null)
    );

    [Theory]
    [MemberData(nameof(StoredEventsWithRequiredData))]
    public Task StoredEvent_KeepsItsFormatWithOnlyTheRequiredData(string name, object @event) =>
        Verify(Serialized(@event)).UseParameters(name);

    [Theory]
    [MemberData(nameof(StoredEvents))]
    public Task StoredEvent_KeepsItsFormat(string name, object @event) =>
        Verify(Serialized(@event)).UseParameters(name);

    [Fact]
    public void AnOrderCanceledBeforeTheReservationIsReadWithoutAShipment()
    {
        var snapshot = File.ReadAllText(SnapshotOf(
            "OrderContractTests.StoredEvent_KeepsItsFormatWithOnlyTheRequiredData_name=OrderCanceled.verified.txt"));

        JsonSerializer.Deserialize<OrderCanceled>(snapshot, MessageSerializer.JsonOptions)!
            .ShipmentId.ShouldBeNull();
    }

    [Theory]
    [MemberData(nameof(CommandsOnTheBusWithRequiredData))]
    public Task CommandOnTheBus_KeepsItsFormatWithOnlyTheRequiredData(string name, object command) =>
        Verify(Serialized(command)).UseParameters(name);

    [Theory]
    [MemberData(nameof(CommandsOnTheBus))]
    public Task CommandOnTheBus_KeepsItsFormat(string name, object command) =>
        Verify(Serialized(command)).UseParameters(name);

    private static TheoryData<string, object> Examples(params object[] messages)
    {
        var examples = new TheoryData<string, object>();
        foreach (var message in messages)
            examples.Add(message.GetType().Name, message);
        return examples;
    }

    private static string Serialized(object message) =>
        JsonSerializer.Serialize(message, message.GetType(), MessageSerializer.JsonOptions);

    private static string SnapshotOf(string fileName, [CallerFilePath] string sourceFile = "") =>
        Path.Combine(Path.GetDirectoryName(sourceFile)!, fileName);

    private static Guid Uuid(int number) => new($"00000000-0000-0000-0000-{number:D12}");
}
