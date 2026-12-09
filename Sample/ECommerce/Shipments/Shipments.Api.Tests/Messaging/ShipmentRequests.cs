using Ogooreck.API;
using Shipments.Messaging;
using static Ogooreck.API.ApiSpecification;
using SandboxWarehouse = Shipments.Sandbox.SandboxWarehouse;

namespace Shipments.Api.Tests.Messaging;

public static class ShipmentRequests
{
    public const string Warehouse = "/sandbox/warehouse";
    public const string Carrier = SandboxWarehouse.Carrier;
    public const string TrackingNumber = "SBX0123456789";

    public static string PackageAction(string orderId, string action) =>
        $"{Warehouse}/shipments/{orderId.Split(':', 4)[3]}/{action}";

    public static TestStep WarehousePage() =>
        Get(Warehouse);

    public static TestStep SendPackage(string orderId) =>
        Post(PackageAction(orderId, "send"));

    public static TestStep RejectPackage(string orderId) =>
        Post(PackageAction(orderId, "reject"));

    public static TestStep DeliverPackage(string orderId) =>
        Post(PackageAction(orderId, "deliver"));

    public static TestStep MarkInStock(Guid productId, bool inStock) =>
        Post($"{Warehouse}/products/{productId}/stock", Form("inStock", inStock));

    public static TestStep WarehouseIsOutOf(Guid productId) =>
        MarkInStock(productId, false);

    public static TestStep WarehouseIsUnreachableFor(ShipmentId shipmentId) =>
        SwitchShipmentFault(shipmentId, SandboxWarehouse.Fault.Unreachable, true);

    public static TestStep StockCheckFailsFor(ShipmentId shipmentId) =>
        SwitchShipmentFault(shipmentId, SandboxWarehouse.Fault.StockCheckFails, true);

    public static TestStep SwitchShipmentFault(ShipmentId shipmentId, SandboxWarehouse.Fault fault, bool on) =>
        Post($"{Warehouse}/shipments/{shipmentId.Tail}/faults/{fault}", Form("on", on));

    public static TestStep WarehouseSendsThePackage(ShipmentId shipmentId) =>
        Publish(new ConfirmPackageSent(shipmentId.Value, Carrier, TrackingNumber, null));

    public static TestStep WarehouseRejectsTheRequest(ShipmentId shipmentId) =>
        Publish(new RejectFulfillment(shipmentId.Value, null));

    public static TestStep WarehouseDeliversThePackage(ShipmentId shipmentId) =>
        Publish(new Shipments.Messaging.DeliverPackage(shipmentId.Value, null));

    private static FormUrlEncodedContent Form(string name, bool value) =>
        new([new KeyValuePair<string, string>(name, value ? "true" : "false")]);
}
