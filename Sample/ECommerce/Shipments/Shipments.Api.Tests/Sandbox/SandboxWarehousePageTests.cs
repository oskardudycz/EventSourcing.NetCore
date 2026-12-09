using Ogooreck.API;
using Shipments.Messaging;
using Shipments.Sandbox;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Shipments.Api.Tests.Messaging.ShipmentRequests;
using SandboxWarehouse = Shipments.Sandbox.SandboxWarehouse;

namespace Shipments.Api.Tests.Sandbox;

public abstract class SandboxWarehousePageTests
{
    private readonly ShipmentsApi api;
    private readonly Time time;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid product = Guid.NewGuid();
    private readonly string orderId = $"urn:ecommerce:order:{Guid.NewGuid()}-1";
    private readonly ShipmentId shipmentId;
    private readonly TestStep[] placedOrder;
    private readonly TestStep[] paidOrder;

    private SandboxWarehousePageTests(ShipmentsApi api)
    {
        this.api = api;
        time = new Time(api);
        shipmentId = ShipmentId.DerivedFrom(orderId);
        placedOrder = [Publish(new ReserveStock(orderId, [new ProductItem(product, 2)], null, null))];
        paidOrder = Scenario(placedOrder, Publish(new RequestFulfillment(shipmentId.Value, null)));
    }

    public class Stock(ShipmentsApi api): SandboxWarehousePageTests(api)
    {
        [Fact]
        public Task ThePage_ListsEveryDemoProductWithItsStock() =>
            api.Given()
                .When(WarehousePage())
                .Then([
                    ExpectResponse(OK,
                        HtmlContaining(DemoProducts.All().Select(demoProduct => demoProduct.Name).ToArray()),
                        HtmlContaining("In stock", "Out of stock"))
                ], ct);

        [Fact]
        public Task TheLimitedEditionIsSoldOut_SoItsOrderIsOutOfStock() =>
            api.Given()
                .When(Publish(new ReserveStock(orderId, [new ProductItem(DemoProducts.SoldOut().Id, 1)], null, null)))
                .Then([
                    ExpectPublished(new ShipmentFailed(
                        shipmentId.Value, orderId, ShipmentFailed.FailureReason.ProductsOutOfStock, time.Now))
                ], ct);

        [Fact]
        public Task MarkingAProductOutOfStock_ReturnsToTheWarehouse() =>
            api.Given()
                .When(MarkInStock(product, false))
                .Then([ExpectResponse(SeeOther, RedirectsTo(Warehouse))], ct);

        [Fact]
        public Task AProductMarkedOutOfStock_LeavesTheNextOrderOfItOutOfStock() =>
            api.Given(MarkInStock(product, false))
                .When(placedOrder[0])
                .Then([
                    ExpectPublished(new ShipmentFailed(
                        shipmentId.Value, orderId, ShipmentFailed.FailureReason.ProductsOutOfStock, time.Now))
                ], ct);
    }

    public class Packages(ShipmentsApi api): SandboxWarehousePageTests(api)
    {
        [Fact]
        public Task APaidOrdersPackage_WaitsOnThePageToBeSentOrRejected() =>
            api.Given(paidOrder)
                .When(WarehousePage())
                .Then([
                    ExpectResponse(OK, HtmlContaining(PackageAction(orderId, "send"), PackageAction(orderId, "reject")))
                ], ct);

        [Fact]
        public Task APaidOrder_IsProcessingUntilThePackageIsSent() =>
            api.Given(placedOrder)
                .When(Publish(new RequestFulfillment(shipmentId.Value, null)))
                .Then([ExpectNothingPublished()], ct);

        [Fact]
        public Task SendingThePackage_ReturnsToTheWarehouse() =>
            api.Given(paidOrder)
                .When(SendPackage(orderId))
                .Then([ExpectResponse(SeeOther, RedirectsTo(Warehouse))], ct);

        [Fact]
        public Task ASentPackage_CompletesTheOrder() =>
            api.Given(paidOrder)
                .When(SendPackage(orderId))
                .Then([
                    ExpectResponse(SeeOther, ctx =>
                    [
                        Satisfying(_ =>
                            ctx.Steps[^1].Published.OfType<PackageWasSent>()
                                .Select(sent => (sent.ShipmentId, sent.ReferenceId, sent.Carrier))
                                .ShouldBe([(shipmentId.Value, orderId, SandboxWarehouse.Carrier)]))
                    ])
                ], ct);

        [Fact]
        public Task ASentPackage_CanBeDeliveredButNotSentAgain() =>
            api.Given(Scenario(paidOrder, SendPackage(orderId)))
                .When(WarehousePage())
                .Then([
                    ExpectResponse(OK,
                        HtmlContaining(PackageAction(orderId, "deliver")),
                        HtmlNotContaining(PackageAction(orderId, "send")))
                ], ct);

        [Fact]
        public Task ADeliveredPackage_OffersNothingMore() =>
            api.Given(Scenario(paidOrder, SendPackage(orderId), DeliverPackage(orderId)))
                .When(WarehousePage())
                .Then([
                    ExpectResponse(OK,
                        HtmlNotContaining(PackageAction(orderId, "deliver"), PackageAction(orderId, "send")))
                ], ct);

        [Fact]
        public Task ARejectedPackage_CancelsTheOrder() =>
            api.Given(paidOrder)
                .When(RejectPackage(orderId))
                .Then([
                    ExpectPublished(
                        new RejectFulfillment(shipmentId.Value, null),
                        new ShipmentFailed(
                            shipmentId.Value, orderId, ShipmentFailed.FailureReason.FulfillmentRejected, time.Now))
                ], ct);

        [Fact]
        public Task ThePage_ListsTheRequestsOfEachShipment() =>
            api.Given(paidOrder)
                .When(WarehousePage())
                .Then([ExpectResponse(OK, HtmlContaining($"stock-check:{product}", $"request:2x{product}"))], ct);

        [Fact]
        public Task SwitchingAFaultOn_ReturnsToTheWarehouse() =>
            api.Given(placedOrder)
                .When(WarehouseIsUnreachableFor(shipmentId))
                .Then([ExpectResponse(SeeOther, RedirectsTo(Warehouse))], ct);

        [Fact]
        public Task AShipmentWithAFaultSwitchedOn_OffersToSwitchItOff() =>
            api.Given(Scenario(placedOrder, StockCheckFailsFor(shipmentId)))
                .When(WarehousePage())
                .Then([
                    ExpectResponse(OK, HtmlContaining(
                        $"/sandbox/warehouse/shipments/{shipmentId.Tail}/faults/StockCheckFails",
                        "Switch off: StockCheckFails"))
                ], ct);

        [Fact]
        public Task SwitchingAFaultOff_LetsTheWarehouseTakeThePackage() =>
            api.Given(Scenario(
                    placedOrder,
                    WarehouseIsUnreachableFor(shipmentId),
                    SwitchShipmentFault(shipmentId, SandboxWarehouse.Fault.Unreachable, false),
                    Publish(new RequestFulfillment(shipmentId.Value, null))))
                .When(SendPackage(orderId))
                .Then([ExpectResponse(SeeOther, RedirectsTo(Warehouse))], ct);

        [Fact]
        public Task AShipmentWhoseRequestFoundTheWarehouseUnreachable_HasNoPackageToSend() =>
            api.Given(Scenario(
                    placedOrder,
                    WarehouseIsUnreachableFor(shipmentId),
                    Publish(new RequestFulfillment(shipmentId.Value, null))))
                .When(SendPackage(orderId))
                .Then([ExpectError(NotFound)], ct);

        [Fact]
        public Task APackageThatTheWarehouseDoesNotHold_IsNotFound() =>
            api.Given()
                .When(SendPackage(orderId))
                .Then([ExpectError(NotFound)], ct);
    }
}
