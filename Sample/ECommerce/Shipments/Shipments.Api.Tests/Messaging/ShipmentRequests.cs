using Ogooreck.API;
using Shipments.Messaging;
using static Ogooreck.API.ApiSpecification;

namespace Shipments.Api.Tests.Messaging;

public static class ShipmentRequests
{
    public const string Warehouse = "/sandbox/warehouse";
    public const string Carrier = SandboxWarehouse.Carrier;
    public const string TrackingNumber = "SBX0123456789";

    public static TestStep MarkInStock(Guid productId, bool inStock) =>
        Post($"{Warehouse}/products/{productId}/stock", Form("inStock", inStock));

    public static TestStep WarehouseIsOutOf(Guid productId) =>
        MarkInStock(productId, false);

    public static TestStep WarehouseIsUnreachableFor(ShipmentId shipmentId) =>
        SwitchShipmentFault(shipmentId, SandboxWarehouse.Fault.Unreachable, true);

    public static TestStep SwitchShipmentFault(ShipmentId shipmentId, SandboxWarehouse.Fault fault, bool on) =>
        Post($"{Warehouse}/shipments/{shipmentId.Tail}/faults/{fault}", Form("on", on));

    public static TestStep WarehouseSendsThePackage(ShipmentId shipmentId) =>
        Publish(new ConfirmPackageSent(shipmentId.Value, Carrier, TrackingNumber, null));

    public static TestStep WarehouseRejectsTheRequest(ShipmentId shipmentId) =>
        Publish(new RejectFulfillment(shipmentId.Value, null));

    public static TestStep WarehouseDeliversThePackage(ShipmentId shipmentId) =>
        Publish(new DeliverPackage(shipmentId.Value, null));

    private static RequestOptions Form(string name, bool value) =>
        new()
        {
            Configure = (request, _) =>
                request.Content = new FormUrlEncodedContent([new(name, value ? "true" : "false")])
        };
}
