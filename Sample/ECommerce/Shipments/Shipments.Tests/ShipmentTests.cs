using Ogooreck.BusinessLogic;
using Shipments.Messaging;
using Shouldly;
using static Shipments.Messaging.ShipmentEvent;

namespace Shipments.Tests;

public class ShipmentTests
{
    private readonly DeciderSpecification<object, ShipmentEvent, Shipment> spec =
        Specification.For<object, ShipmentEvent, Shipment>(ShipmentDecider.Decide, Shipment.Evolve, Shipment.Initial);

    private static readonly Action<ShipmentEvent[]> Nothing = events => events.ShouldBeEmpty();

    private const string Carrier = "DHL";
    private const string TrackingNumber = "JD014600006281234567";

    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private readonly string shipmentId;
    private readonly ProductItem[] available;
    private readonly ProductItem[] partlyAvailable;
    private readonly DateTimeOffset now = DateTimeOffset.Now;

    private readonly ShipmentEvent.StockReserved reserved;
    private readonly FulfillmentRequested fulfillmentRequested;
    private readonly FulfillmentRejected rejected;
    private readonly ShipmentEvent.PackageWasSent sent;

    public ShipmentTests()
    {
        shipmentId = ShipmentId.DerivedFrom(referenceId).Value;
        var availableItem = new ProductItem(Guid.NewGuid(), 2);
        var unavailableItem = new ProductItem(Guid.NewGuid(), 1);
        available = [availableItem];
        partlyAvailable = [availableItem, unavailableItem];

        reserved = new ShipmentEvent.StockReserved(shipmentId, referenceId, available, now);
        fulfillmentRequested = new FulfillmentRequested(shipmentId, available, now);
        rejected = new FulfillmentRejected(shipmentId, now);
        sent = new ShipmentEvent.PackageWasSent(shipmentId, Carrier, TrackingNumber, now);
    }

    [Fact]
    public void ReservingWithEveryProductAvailable_EmitsStockReserved() =>
        spec.Given()
            .When(new ReserveStock(referenceId, available, true, now))
            .Then(reserved);

    [Fact]
    public void ReservingWithAnUnavailableProduct_EmitsProductWasOutOfStock() =>
        spec.Given()
            .When(new ReserveStock(referenceId, partlyAvailable, false, now))
            .Then(new ProductWasOutOfStock(shipmentId, referenceId, partlyAvailable, now));

    [Fact]
    public void ReservingAnAlreadyReservedShipment_EmitsNothing() =>
        spec.Given(reserved)
            .When(new ReserveStock(referenceId, available, true, now))
            .Then(Nothing);

    [Fact]
    public void SendingAReservedShipment_EmitsFulfillmentRequested() =>
        spec.Given(reserved)
            .When(new RequestFulfillment(shipmentId, now))
            .Then(fulfillmentRequested);

    [Fact]
    public void RequestingFulfillmentTwice_EmitsNothing() =>
        spec.Given(reserved, fulfillmentRequested)
            .When(new RequestFulfillment(shipmentId, now))
            .Then(Nothing);

    [Fact]
    public void SendingWithoutAReservation_EmitsNothing() =>
        spec.Given()
            .When(new RequestFulfillment(shipmentId, now))
            .Then(Nothing);

    [Fact]
    public void SendingAnAlreadySentPackage_EmitsNothing() =>
        spec.Given(reserved, fulfillmentRequested, sent)
            .When(new RequestFulfillment(shipmentId, now))
            .Then(Nothing);

    [Fact]
    public void ConfirmingThePackageSent_EmitsPackageWasSentWithTheCarrierAndTrackingNumber() =>
        spec.Given(reserved, fulfillmentRequested)
            .When(new ConfirmPackageSent(shipmentId, Carrier, TrackingNumber, now))
            .Then(sent);

    [Fact]
    public void ConfirmingAPackageSentWithoutAFulfillmentRequest_EmitsNothing() =>
        spec.Given(reserved)
            .When(new ConfirmPackageSent(shipmentId, Carrier, TrackingNumber, now))
            .Then(Nothing);

    [Fact]
    public void ConfirmingThePackageSentTwice_EmitsNothing() =>
        spec.Given(reserved, fulfillmentRequested, sent)
            .When(new ConfirmPackageSent(shipmentId, Carrier, TrackingNumber, now))
            .Then(Nothing);

    [Fact]
    public void ConfirmingThePackageSentAfterTheStockWasReleased_EmitsNothing() =>
        spec.Given(reserved, fulfillmentRequested, new StockReleased(shipmentId, now))
            .When(new ConfirmPackageSent(shipmentId, Carrier, TrackingNumber, now))
            .Then(Nothing);

    [Fact]
    public void DeliveringSentPackage_EmitsPackageWasDelivered() =>
        spec.Given(reserved, fulfillmentRequested, sent)
            .When(new DeliverPackage(shipmentId, now))
            .Then(new PackageWasDelivered(shipmentId, now));

    [Fact]
    public void DeliveringAReservedButUnsentShipment_EmitsNothing() =>
        spec.Given(reserved)
            .When(new DeliverPackage(shipmentId, now))
            .Then(Nothing);

    [Fact]
    public void DeliveringAlreadyDeliveredPackage_EmitsNothing() =>
        spec.Given(reserved, fulfillmentRequested, sent, new PackageWasDelivered(shipmentId, now))
            .When(new DeliverPackage(shipmentId, now))
            .Then(Nothing);

    [Fact]
    public void ReleasingAReservedShipment_EmitsStockReleased() =>
        spec.Given(reserved)
            .When(new ReleaseStock(shipmentId, now))
            .Then(new StockReleased(shipmentId, now));

    [Fact]
    public void ReleasingStockWaitingForFulfillment_EmitsStockReleased() =>
        spec.Given(reserved, fulfillmentRequested)
            .When(new ReleaseStock(shipmentId, now))
            .Then(new StockReleased(shipmentId, now));

    [Fact]
    public void ReleasingASentPackage_EmitsNothingBecauseTheGoodsHaveLeft() =>
        spec.Given(reserved, fulfillmentRequested, sent)
            .When(new ReleaseStock(shipmentId, now))
            .Then(Nothing);

    [Fact]
    public void ReleasingTwice_EmitsNothing() =>
        spec.Given(reserved, new StockReleased(shipmentId, now))
            .When(new ReleaseStock(shipmentId, now))
            .Then(Nothing);

    [Fact]
    public void RejectingARequestedFulfillment_EmitsFulfillmentRejected() =>
        spec.Given(reserved, fulfillmentRequested)
            .When(new RejectFulfillment(shipmentId, now))
            .Then(rejected);

    [Fact]
    public void RejectingWithoutAFulfillmentRequest_EmitsNothing() =>
        spec.Given(reserved)
            .When(new RejectFulfillment(shipmentId, now))
            .Then(Nothing);

    [Fact]
    public void RejectingAfterThePackageWasSent_EmitsNothing() =>
        spec.Given(reserved, fulfillmentRequested, sent)
            .When(new RejectFulfillment(shipmentId, now))
            .Then(Nothing);

    [Fact]
    public void RejectingTwice_EmitsNothing() =>
        spec.Given(reserved, fulfillmentRequested, rejected)
            .When(new RejectFulfillment(shipmentId, now))
            .Then(Nothing);

    [Fact]
    public void ConfirmingThePackageSentAfterARejection_EmitsNothing() =>
        spec.Given(reserved, fulfillmentRequested, rejected)
            .When(new ConfirmPackageSent(shipmentId, Carrier, TrackingNumber, now))
            .Then(Nothing);

    [Fact]
    public void ReleasingStockAfterARejection_EmitsStockReleased() =>
        spec.Given(reserved, fulfillmentRequested, rejected)
            .When(new ReleaseStock(shipmentId, now))
            .Then(new StockReleased(shipmentId, now));
}
