using Ogooreck.API;
using Shipments.Messaging;
using Shouldly;
using Xunit;
using static Ogooreck.API.ApiSpecification;
using static Shipments.Api.Tests.Messaging.ShipmentRequests;

namespace Shipments.Api.Tests.Messaging;

public abstract class ShipmentsApiTests
{
    private const string NotImplemented = "Not implemented: shipments module";

    private readonly ShipmentsApi api;
    private readonly Time time = new();
    private readonly SandboxWarehouse warehouse = new();
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly string referenceId = $"urn:ecommerce:order:{Guid.NewGuid()}";
    private readonly ShipmentId shipmentId;
    private readonly ProductItem shoes = new(Guid.NewGuid(), 2);
    private readonly ProductItem shirt = new(Guid.NewGuid(), 1);
    private readonly ProductItem[] products;

    private readonly TestStep[] reservedStock;
    private readonly TestStep[] requestedFulfillment;
    private readonly TestStep[] sentPackage;

    private ShipmentsApiTests(ShipmentsApi api)
    {
        this.api = api;
        shipmentId = ShipmentId.DerivedFrom(referenceId);
        products = [shoes];
        reservedStock = [Publish(new ReserveStock(referenceId, products, null, null))];
        requestedFulfillment = Scenario(reservedStock, Publish(new RequestFulfillment(shipmentId.Value, null)));
        sentPackage = Scenario(requestedFulfillment, WarehouseSendsThePackage(shipmentId));
    }

    public class ReservingStock(ShipmentsApi api): ShipmentsApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public Task ReserveStock_SetsTheProductsAsideAndTellsTheRequester_WhenEverythingIsAvailable() =>
            api.Given()
                .When(Publish(new ReserveStock(referenceId, products, null, null)))
                .Then([
                    ExpectAppended(
                        new ShipmentEvent.StockReserved(shipmentId.Value, referenceId, products, time.Now)),
                    ExpectPublished(new StockReserved(shipmentId.Value, referenceId, time.Now))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task ReserveStock_FailsTheShipment_WhenAProductIsOutOfStock()
        {
            ProductItem[] productItems = [shoes, shirt];

            return api.Given(WarehouseIsOutOf(shirt.ProductId))
                .When(Publish(new ReserveStock(referenceId, productItems, null, null)))
                .Then([
                    ExpectAppended(new ShipmentEvent.ProductWasOutOfStock(
                        shipmentId.Value, referenceId, productItems, time.Now)),
                    ExpectPublished(new ShipmentFailed(
                        shipmentId.Value, referenceId, ShipmentFailed.FailureReason.ProductsOutOfStock, time.Now))
                ], ct);
        }

        [Fact(Skip = NotImplemented)]
        public async Task ReserveStock_DoesNotAskTheFulfillmentServiceYet()
        {
            await api.Given()
                .When(Publish(new ReserveStock(referenceId, products, null, null)))
                .Then([], ct);

            warehouse.RequestsFor(shipmentId).ShouldBe([StockCheckOf(shoes)]);
        }

        [Fact(Skip = NotImplemented)]
        public Task ReserveStock_ChangesNothing_ForTheSameReferenceAgain() =>
            api.Given(reservedStock)
                .When(Publish(new ReserveStock(referenceId, products, null, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class RequestingFulfillment(ShipmentsApi api): ShipmentsApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public async Task RequestFulfillment_AsksTheFulfillmentServiceForTheReservedProducts()
        {
            await api.Given(reservedStock)
                .When(Publish(new RequestFulfillment(shipmentId.Value, null)))
                .Then([
                    ExpectAppended(new ShipmentEvent.FulfillmentRequested(shipmentId.Value, products, time.Now)),
                    ExpectNothingPublished()
                ], ct);

            warehouse.RequestsFor(shipmentId).ShouldBe([StockCheckOf(shoes), RequestOf(shoes)]);
        }

        [Fact(Skip = NotImplemented)]
        public Task RequestFulfillment_KeepsTheRequestWithoutTellingAnyone_WhenTheFulfillmentServiceIsUnreachable() =>
            api.Given(reservedStock, WarehouseIsUnreachableFor(shipmentId))
                .When(Publish(new RequestFulfillment(shipmentId.Value, null)))
                .Then([
                    ExpectAppended(new ShipmentEvent.FulfillmentRequested(shipmentId.Value, products, time.Now)),
                    ExpectNothingPublished()
                ], ct);

        [Fact(Skip = NotImplemented)]
        public async Task RequestFulfillment_ChangesNothing_ForARequestedFulfillment()
        {
            await api.Given(requestedFulfillment)
                .When(Publish(new RequestFulfillment(shipmentId.Value, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

            warehouse.RequestsFor(shipmentId).Count(request => request == RequestOf(shoes)).ShouldBe(1);
        }

        [Fact(Skip = NotImplemented)]
        public async Task RequestFulfillment_ChangesNothing_WhenAProductWasOutOfStock()
        {
            await api.Given(
                    WarehouseIsOutOf(shoes.ProductId),
                    Publish(new ReserveStock(referenceId, products, null, null)))
                .When(Publish(new RequestFulfillment(shipmentId.Value, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);

            warehouse.RequestsFor(shipmentId).ShouldBe([StockCheckOf(shoes)]);
        }

        [Fact(Skip = NotImplemented)]
        public Task RequestFulfillment_ChangesNothing_WithoutAReservation() =>
            api.Given()
                .When(Publish(new RequestFulfillment(shipmentId.Value, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class SendingThePackage(ShipmentsApi api): ShipmentsApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public Task ConfirmPackageSent_TellsTheRequesterTheCarrierAndTheTrackingNumber() =>
            api.Given(requestedFulfillment)
                .When(WarehouseSendsThePackage(shipmentId))
                .Then([
                    ExpectAppended(
                        new ShipmentEvent.PackageWasSent(shipmentId.Value, Carrier, TrackingNumber, time.Now)),
                    ExpectPublished(
                        new PackageWasSent(shipmentId.Value, referenceId, Carrier, TrackingNumber, time.Now))
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task RejectFulfillment_FailsTheShipment_ForARequestedFulfillment() =>
            api.Given(requestedFulfillment)
                .When(WarehouseRejectsTheRequest(shipmentId))
                .Then([
                    ExpectAppended(new ShipmentEvent.FulfillmentRejected(shipmentId.Value, time.Now)),
                    ExpectPublished(new ShipmentFailed(
                        shipmentId.Value, referenceId, ShipmentFailed.FailureReason.FulfillmentRejected, time.Now))
                ], ct);
    }

    public class DeliveringThePackage(ShipmentsApi api): ShipmentsApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public Task DeliverPackage_RecordsTheDeliveryWithoutTellingAnyone_ForASentPackage() =>
            api.Given(sentPackage)
                .When(WarehouseDeliversThePackage(shipmentId))
                .Then([
                    ExpectAppended(new ShipmentEvent.PackageWasDelivered(shipmentId.Value, time.Now)),
                    ExpectNothingPublished()
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task DeliverPackage_ChangesNothing_ForAPackageThatWasNotSent() =>
            api.Given(reservedStock)
                .When(WarehouseDeliversThePackage(shipmentId))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    public class ReleasingStock(ShipmentsApi api): ShipmentsApiTests(api)
    {
        [Fact(Skip = NotImplemented)]
        public Task ReleaseStock_PutsTheProductsBackWithoutTellingAnyone_ForReservedStock() =>
            api.Given(reservedStock)
                .When(Publish(new ReleaseStock(shipmentId.Value, null)))
                .Then([
                    ExpectAppended(new ShipmentEvent.StockReleased(shipmentId.Value, time.Now)),
                    ExpectNothingPublished()
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task ReleaseStock_PutsTheProductsBack_WhenTheFulfillmentServiceWasUnreachable() =>
            api.Given(
                    reservedStock,
                    WarehouseIsUnreachableFor(shipmentId),
                    Publish(new RequestFulfillment(shipmentId.Value, null)))
                .When(Publish(new ReleaseStock(shipmentId.Value, null)))
                .Then([
                    ExpectAppended(new ShipmentEvent.StockReleased(shipmentId.Value, time.Now)),
                    ExpectNothingPublished()
                ], ct);

        [Fact(Skip = NotImplemented)]
        public Task ReleaseStock_ChangesNothing_ForASentPackage() =>
            api.Given(sentPackage)
                .When(Publish(new ReleaseStock(shipmentId.Value, null)))
                .Then([ExpectNothingAppended(), ExpectNothingPublished()], ct);
    }

    private static string StockCheckOf(ProductItem productItem) =>
        $"stock-check:{productItem.ProductId}";

    private static string RequestOf(ProductItem productItem) =>
        $"request:{productItem.Quantity}x{productItem.ProductId}";
}
