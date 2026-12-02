using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Orders.Api.Tests.CustomerOrders;

public static class ShipmentRequests
{
    public const string Warehouse = "/sandbox/warehouse";
    public const string Carrier = "Sandbox Express";
    public const string TrackingNumber = "SBX0123456789";

    public static TestStep MarkInStock(Guid productId, bool inStock) =>
        Post($"{Warehouse}/products/{productId}/stock", Form("inStock", inStock));

    public static TestStep WarehouseIsOutOf(Guid productId) =>
        MarkInStock(productId, false);

    public static TestStep WarehouseSendsThePackage(ShipmentId shipmentId) =>
        Publish(new ConfirmPackageSent(shipmentId.Value, Carrier, TrackingNumber, null));

    private static RequestOptions Form(string name, bool value) =>
        new()
        {
            Configure = (request, _) =>
                request.Content = new FormUrlEncodedContent([new(name, value ? "true" : "false")])
        };
}
