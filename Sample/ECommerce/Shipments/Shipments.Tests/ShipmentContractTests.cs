using System.Globalization;
using System.Text.Json;
using Core.Messaging;
using Shipments.Messaging;
using static Shipments.Messaging.ShipmentEvent;

namespace Shipments.Tests;

public class ShipmentContractTests
{
    private static readonly string ShipmentId = $"urn:ecommerce:shipment:{Uuid(1)}";
    private static readonly string ReferenceId = $"urn:ecommerce:order:{Uuid(2)}";
    private static readonly ProductItem[] ProductItems = [new(Uuid(3), 2)];
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-01-01T12:00:00Z", CultureInfo.InvariantCulture);

    public static TheoryData<string, object> StoredEvents() => Examples(
        new ShipmentEvent.StockReserved(ShipmentId, ReferenceId, ProductItems, At),
        new ProductWasOutOfStock(ShipmentId, ReferenceId, ProductItems, At),
        new FulfillmentRequested(ShipmentId, ProductItems, At),
        new FulfillmentRejected(ShipmentId, At),
        new ShipmentEvent.PackageWasSent(ShipmentId, "DHL", "TRACK-1", At),
        new PackageWasDelivered(ShipmentId, At),
        new StockReleased(ShipmentId, At)
    );

    public static TheoryData<string, object> CommandsOnTheBus() => Examples(
        new ReserveStock(ReferenceId, ProductItems, true, At),
        new RequestFulfillment(ShipmentId, At),
        new ReleaseStock(ShipmentId, At),
        new ConfirmPackageSent(ShipmentId, "DHL", "TRACK-1", At),
        new RejectFulfillment(ShipmentId, At),
        new DeliverPackage(ShipmentId, At)
    );

    public static TheoryData<string, object> CommandsOnTheBusWithRequiredData() => Examples(
        new ReserveStock(ReferenceId, ProductItems, null, null),
        new RequestFulfillment(ShipmentId, null),
        new ReleaseStock(ShipmentId, null),
        new ConfirmPackageSent(ShipmentId, "DHL", "TRACK-1", null),
        new RejectFulfillment(ShipmentId, null),
        new DeliverPackage(ShipmentId, null)
    );

    public static TheoryData<string, object> PublishedEvents() => Examples(
        new Messaging.StockReserved(ShipmentId, ReferenceId, At),
        new Messaging.PackageWasSent(ShipmentId, ReferenceId, "DHL", "TRACK-1", At),
        new ShipmentFailed(ShipmentId, ReferenceId, ShipmentFailed.FailureReason.ProductsOutOfStock, At)
    );

    [Theory]
    [MemberData(nameof(StoredEvents))]
    public Task StoredEvent_KeepsItsFormat(string name, object @event) =>
        Verify(Serialized(@event)).UseParameters(name);

    [Theory]
    [MemberData(nameof(CommandsOnTheBusWithRequiredData))]
    public Task CommandOnTheBus_KeepsItsFormatWithOnlyTheRequiredData(string name, object command) =>
        Verify(Serialized(command)).UseParameters(name);

    [Theory]
    [MemberData(nameof(CommandsOnTheBus))]
    public Task CommandOnTheBus_KeepsItsFormat(string name, object command) =>
        Verify(Serialized(command)).UseParameters(name);

    [Theory]
    [MemberData(nameof(PublishedEvents))]
    public Task PublishedEvent_KeepsItsFormat(string name, object @event) =>
        Verify(Serialized(@event)).UseParameters(name);

    private static TheoryData<string, object> Examples(params object[] messages)
    {
        var examples = new TheoryData<string, object>();
        foreach (var message in messages)
            examples.Add(message.GetType().Name, message);
        return examples;
    }

    private static string Serialized(object message) =>
        JsonSerializer.Serialize(message, message.GetType(), MessageSerializer.JsonOptions);

    private static Guid Uuid(int number) => new($"00000000-0000-0000-0000-{number:D12}");
}
