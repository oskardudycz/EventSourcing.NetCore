using Bielu.AspNetCore.AsyncApi.Attributes;

namespace Shipments.Messaging;

[AsyncApi("shipments")]
public class ShipmentsMessageHandlers
{
    [Channel("shipments-requests")]
    [ReceiveOperation(typeof(ReserveStock), OperationId = "shipments-requests_receive_reserveStock",
        Description = "Sets aside the requested products, or answers that they are out of stock.")]
    [Message(typeof(ReserveStock), Title = nameof(ReserveStock),
        Description = "Asks the warehouse to set aside the products, so that nobody else can buy them.")]
    public void ReserveStock(ReserveStock command) => throw new NotImplementedException();

    [Channel("shipments-requests")]
    [ReceiveOperation(typeof(RequestFulfillment), OperationId = "shipments-requests_receive_requestFulfillment",
        Description = "Asks the fulfillment service to send the products that are set aside.")]
    [Message(typeof(RequestFulfillment), Title = nameof(RequestFulfillment),
        Description = "Asks the fulfillment service to pick, pack and send the products that are set aside.")]
    public void RequestFulfillment(RequestFulfillment command) => throw new NotImplementedException();

    [Channel("shipments-requests")]
    [ReceiveOperation(typeof(ReleaseStock), OperationId = "shipments-requests_receive_releaseStock",
        Description = "Puts the products that are set aside back on sale.")]
    [Message(typeof(ReleaseStock), Title = nameof(ReleaseStock),
        Description = "Puts the products that are set aside back on sale.")]
    public void ReleaseStock(ReleaseStock command) => throw new NotImplementedException();

    [Channel("shipments-internal")]
    [ReceiveOperation(typeof(ConfirmPackageSent), OperationId = "shipments-internal_receive_confirmPackageSent",
        Description = "Records that the package was sent.")]
    [Message(typeof(ConfirmPackageSent), Title = nameof(ConfirmPackageSent),
        Description = "The fulfillment service's answer: the package was sent, with this carrier and tracking number.")]
    public void ConfirmPackageSent(ConfirmPackageSent command) => throw new NotImplementedException();

    [Channel("shipments-internal")]
    [ReceiveOperation(typeof(RejectFulfillment), OperationId = "shipments-internal_receive_rejectFulfillment",
        Description = "Records that the fulfillment service will not send the package.")]
    [Message(typeof(RejectFulfillment), Title = nameof(RejectFulfillment),
        Description = "The fulfillment service's answer: it will not send the package.")]
    public void RejectFulfillment(RejectFulfillment command) => throw new NotImplementedException();

    [Channel("shipments-internal")]
    [ReceiveOperation(typeof(DeliverPackage), OperationId = "shipments-internal_receive_deliverPackage",
        Description = "Records that the package was delivered.")]
    [Message(typeof(DeliverPackage), Title = nameof(DeliverPackage),
        Description = "Records that the carrier delivered the package.")]
    public void DeliverPackage(DeliverPackage command) => throw new NotImplementedException();

    [Channel("shipments-responses")]
    [SendOperation(typeof(StockReserved), OperationId = "shipments-responses_send_onStockReserved",
        Description = "Tells the requester that its products are set aside.")]
    [Message(typeof(StockReserved), Title = nameof(StockReserved),
        Description = "The warehouse set aside the products for the requester.")]
    public void OnStockReserved(StockReserved @event) => throw new NotImplementedException();

    [Channel("shipments-responses")]
    [SendOperation(typeof(PackageWasSent), OperationId = "shipments-responses_send_onPackageWasSent",
        Description = "Tells the requester that its package was sent.")]
    [Message(typeof(PackageWasSent), Title = nameof(PackageWasSent),
        Description = "The package left the warehouse. It carries the carrier and the tracking number.")]
    public void OnPackageWasSent(PackageWasSent @event) => throw new NotImplementedException();

    [Channel("shipments-responses")]
    [SendOperation(typeof(ShipmentFailed), OperationId = "shipments-responses_send_onProductWasOutOfStock",
        Description = "Tells the requester that its products cannot ship.")]
    [Message(typeof(ShipmentFailed), Title = nameof(ShipmentFailed), Description = ShipmentFailedDescription)]
    public void OnProductWasOutOfStock(ShipmentFailed @event) => throw new NotImplementedException();

    [Channel("shipments-responses")]
    [SendOperation(typeof(ShipmentFailed), OperationId = "shipments-responses_send_onFulfillmentRejected",
        Description = "Tells the requester that its products cannot ship.")]
    [Message(typeof(ShipmentFailed), Title = nameof(ShipmentFailed), Description = ShipmentFailedDescription)]
    public void OnFulfillmentRejected(ShipmentFailed @event) => throw new NotImplementedException();

    private const string ShipmentFailedDescription =
        "The products cannot ship. The reason tells if they are out of stock or the fulfillment service rejected the request.";
}
