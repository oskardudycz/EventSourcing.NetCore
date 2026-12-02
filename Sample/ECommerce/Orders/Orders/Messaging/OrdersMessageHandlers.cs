using Bielu.AspNetCore.AsyncApi.Attributes;

namespace Orders.Messaging;

[AsyncApi("orders")]
public class OrdersInternalMessageHandlers
{
    [Channel("orders-internal")]
    [ReceiveOperation(typeof(CloseUnpaidOrder), OperationId = "orders-internal_receive_closeUnpaidOrder",
        Description = "Closes the order if it is still unpaid at its due date.")]
    [Message(typeof(CloseUnpaidOrder), Title = nameof(CloseUnpaidOrder), Description = "Closes an order that is still unpaid at its due date. An order that was not sent is canceled. An order that was sent is closed as unpaid.")]
    public void CloseUnpaidOrder(CloseUnpaidOrder command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [ReceiveOperation(typeof(PlaceOrder), OperationId = "orders-internal_receive_placeOrder",
        Description = "Places the order.")]
    [Message(typeof(PlaceOrder), Title = nameof(PlaceOrder), Description = PlaceOrderDescription)]
    public void PlaceOrder(PlaceOrder command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [ReceiveOperation(typeof(RecordOrderPackageSent), OperationId = "orders-internal_receive_recordOrderPackageSent",
        Description = "Records that the package was sent. Then the shop charges the customer.")]
    [Message(typeof(RecordOrderPackageSent), Title = nameof(RecordOrderPackageSent), Description = RecordOrderPackageSentDescription)]
    public void RecordOrderPackageSent(RecordOrderPackageSent command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [ReceiveOperation(typeof(RecordOrderPaymentAuthorization), OperationId = "orders-internal_receive_recordOrderPaymentAuthorization",
        Description = "Records that the payment is authorized. If the products are set aside too, the order is confirmed.")]
    [Message(typeof(RecordOrderPaymentAuthorization), Title = nameof(RecordOrderPaymentAuthorization), Description = RecordOrderPaymentAuthorizationDescription)]
    public void RecordOrderPaymentAuthorization(RecordOrderPaymentAuthorization command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [ReceiveOperation(typeof(RecordOrderPaymentCapture), OperationId = "orders-internal_receive_recordOrderPaymentCapture",
        Description = "Records that the customer was charged. If the package was sent, the order is completed.")]
    [Message(typeof(RecordOrderPaymentCapture), Title = nameof(RecordOrderPaymentCapture), Description = RecordOrderPaymentCaptureDescription)]
    public void RecordOrderPaymentCapture(RecordOrderPaymentCapture command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [ReceiveOperation(typeof(RecordOrderPaymentFailure), OperationId = "orders-internal_receive_recordOrderPaymentFailure",
        Description = "Records that the payment failed. The order waits for the customer to pay again, until its due date.")]
    [Message(typeof(RecordOrderPaymentFailure), Title = nameof(RecordOrderPaymentFailure), Description = RecordOrderPaymentFailureDescription)]
    public void RecordOrderPaymentFailure(RecordOrderPaymentFailure command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [ReceiveOperation(typeof(RecordOrderShipmentFailure), OperationId = "orders-internal_receive_recordOrderShipmentFailure",
        Description = "Records that the products cannot ship. The order is canceled when the payment has answered.")]
    [Message(typeof(RecordOrderShipmentFailure), Title = nameof(RecordOrderShipmentFailure), Description = RecordOrderShipmentFailureDescription)]
    public void RecordOrderShipmentFailure(RecordOrderShipmentFailure command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [ReceiveOperation(typeof(RecordOrderStockReservation), OperationId = "orders-internal_receive_recordOrderStockReservation",
        Description = "Records that the products are set aside. If the payment is authorized too, the order is confirmed.")]
    [Message(typeof(RecordOrderStockReservation), Title = nameof(RecordOrderStockReservation), Description = RecordOrderStockReservationDescription)]
    public void RecordOrderStockReservation(RecordOrderStockReservation command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [SendOperation(typeof(RecordOrderPackageSent), OperationId = "orders-internal_send_onPackageWasSent",
        Description = "Records on the order that the package was sent.")]
    [Message(typeof(RecordOrderPackageSent), Title = nameof(RecordOrderPackageSent), Description = RecordOrderPackageSentDescription)]
    public void OnPackageWasSent(RecordOrderPackageSent command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [SendOperation(typeof(RecordOrderPaymentAuthorization), OperationId = "orders-internal_send_onPaymentAuthorized",
        Description = "Records on the order that the payment is authorized.")]
    [Message(typeof(RecordOrderPaymentAuthorization), Title = nameof(RecordOrderPaymentAuthorization), Description = RecordOrderPaymentAuthorizationDescription)]
    public void OnPaymentAuthorized(RecordOrderPaymentAuthorization command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [SendOperation(typeof(RecordOrderPaymentCapture), OperationId = "orders-internal_send_onPaymentCaptured",
        Description = "Records on the order that the customer was charged.")]
    [Message(typeof(RecordOrderPaymentCapture), Title = nameof(RecordOrderPaymentCapture), Description = RecordOrderPaymentCaptureDescription)]
    public void OnPaymentCaptured(RecordOrderPaymentCapture command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [SendOperation(typeof(RecordOrderPaymentFailure), OperationId = "orders-internal_send_onPaymentFailed",
        Description = "Records on the order that the payment failed.")]
    [Message(typeof(RecordOrderPaymentFailure), Title = nameof(RecordOrderPaymentFailure), Description = RecordOrderPaymentFailureDescription)]
    public void OnPaymentFailed(RecordOrderPaymentFailure command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [SendOperation(typeof(RecordOrderShipmentFailure), OperationId = "orders-internal_send_onShipmentFailed",
        Description = "Records on the order that the products cannot ship.")]
    [Message(typeof(RecordOrderShipmentFailure), Title = nameof(RecordOrderShipmentFailure), Description = RecordOrderShipmentFailureDescription)]
    public void OnShipmentFailed(RecordOrderShipmentFailure command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [SendOperation(typeof(PlaceOrder), OperationId = "orders-internal_send_onShoppingCartCheckedOut",
        Description = "Places an order for the checked-out shopping cart.")]
    [Message(typeof(PlaceOrder), Title = nameof(PlaceOrder), Description = PlaceOrderDescription)]
    public void OnShoppingCartCheckedOut(PlaceOrder command) => throw new NotImplementedException();

    [Channel("orders-internal")]
    [SendOperation(typeof(RecordOrderStockReservation), OperationId = "orders-internal_send_onStockReserved",
        Description = "Records on the order that the products are set aside.")]
    [Message(typeof(RecordOrderStockReservation), Title = nameof(RecordOrderStockReservation), Description = RecordOrderStockReservationDescription)]
    public void OnStockReserved(RecordOrderStockReservation command) => throw new NotImplementedException();

    private const string PlaceOrderDescription =
        "Places an order for the products of a checked-out shopping cart, at the prices of the checkout.";

    private const string RecordOrderPackageSentDescription =
        "Records that the package left the warehouse, with the carrier and the tracking number.";

    private const string RecordOrderPaymentAuthorizationDescription =
        "Records that the order's payment is authorized. The customer is not charged yet.";

    private const string RecordOrderPaymentCaptureDescription =
        "Records that the customer was charged for the order.";

    private const string RecordOrderPaymentFailureDescription =
        "Records that the order's payment failed.";

    private const string RecordOrderShipmentFailureDescription =
        "Records that the order's products cannot ship, and why.";

    private const string RecordOrderStockReservationDescription =
        "Records that the warehouse set aside the order's products.";
}

[AsyncApi("orders")]
public class OrdersShoppingCartsExternalMessageHandlers
{
    [Channel("orders-shopping_carts-external")]
    [ReceiveOperation(typeof(ShoppingCartCheckedOut), OperationId = "orders-shopping_carts-external_receive_onShoppingCartCheckedOut",
        Description = "Starts an order for the checked-out shopping cart.")]
    [Message(typeof(ShoppingCartCheckedOut), Title = nameof(ShoppingCartCheckedOut), Description = "The customer checked out the shopping cart. It carries the customer, the products, their prices and the total.")]
    public void OnShoppingCartCheckedOut(ShoppingCartCheckedOut @event) => throw new NotImplementedException();
}

[AsyncApi("orders")]
public class OrdersPaymentsResponsesMessageHandlers
{
    [Channel("orders-payments-responses")]
    [ReceiveOperation(typeof(PaymentAuthorized), OperationId = "orders-payments-responses_receive_onPaymentAuthorized",
        Description = "Passes the authorized payment on to the order.")]
    [Message(typeof(PaymentAuthorized), Title = nameof(PaymentAuthorized), Description = "The payment is authorized: the payment provider keeps the amount for the requester. The customer is not charged yet.")]
    public void OnPaymentAuthorized(PaymentAuthorized @event) => throw new NotImplementedException();

    [Channel("orders-payments-responses")]
    [ReceiveOperation(typeof(PaymentCaptured), OperationId = "orders-payments-responses_receive_onPaymentCaptured",
        Description = "Passes the charge on to the order.")]
    [Message(typeof(PaymentCaptured), Title = nameof(PaymentCaptured), Description = "The customer was charged.")]
    public void OnPaymentCaptured(PaymentCaptured @event) => throw new NotImplementedException();

    [Channel("orders-payments-responses")]
    [ReceiveOperation(typeof(PaymentFailed), OperationId = "orders-payments-responses_receive_onPaymentFailed",
        Description = "Passes the failed payment on to the order.")]
    [Message(typeof(PaymentFailed), Title = nameof(PaymentFailed), Description = "The payment failed: the customer did not authorize it in time, the authorization ran out, or charging the customer failed.")]
    public void OnPaymentFailed(PaymentFailed @event) => throw new NotImplementedException();
}

[AsyncApi("orders")]
public class OrdersShipmentsResponsesMessageHandlers
{
    [Channel("orders-shipments-responses")]
    [ReceiveOperation(typeof(PackageWasSent), OperationId = "orders-shipments-responses_receive_onPackageWasSent",
        Description = "Passes the sent package on to the order.")]
    [Message(typeof(PackageWasSent), Title = nameof(PackageWasSent), Description = "The package left the warehouse. It carries the carrier and the tracking number.")]
    public void OnPackageWasSent(PackageWasSent @event) => throw new NotImplementedException();

    [Channel("orders-shipments-responses")]
    [ReceiveOperation(typeof(ShipmentFailed), OperationId = "orders-shipments-responses_receive_onShipmentFailed",
        Description = "Passes the failed shipment on to the order.")]
    [Message(typeof(ShipmentFailed), Title = nameof(ShipmentFailed), Description = "The products cannot ship. The reason tells if they are out of stock or the fulfillment service rejected the request.")]
    public void OnShipmentFailed(ShipmentFailed @event) => throw new NotImplementedException();

    [Channel("orders-shipments-responses")]
    [ReceiveOperation(typeof(StockReserved), OperationId = "orders-shipments-responses_receive_onStockReserved",
        Description = "Passes the products that are set aside on to the order.")]
    [Message(typeof(StockReserved), Title = nameof(StockReserved), Description = "The warehouse set aside the products for the requester.")]
    public void OnStockReserved(StockReserved @event) => throw new NotImplementedException();
}

[AsyncApi("orders")]
public class PaymentsRequestsMessageHandlers
{
    [Channel("payments-requests")]
    [SendOperation(typeof(CancelPayment), OperationId = "payments-requests_send_onOrderCanceled",
        Description = "Cancels the authorized payment when the order is canceled.")]
    [Message(typeof(CancelPayment), Title = nameof(CancelPayment), Description = CancelPaymentDescription)]
    public void OnOrderCanceled(CancelPayment command) => throw new NotImplementedException();

    [Channel("payments-requests")]
    [SendOperation(typeof(CapturePayment), OperationId = "payments-requests_send_onOrderPaymentDue",
        Description = "Asks to charge the customer when the package was sent.")]
    [Message(typeof(CapturePayment), Title = nameof(CapturePayment), Description = "Asks to charge the customer the authorized amount.")]
    public void OnOrderPaymentDue(CapturePayment command) => throw new NotImplementedException();

    [Channel("payments-requests")]
    [SendOperation(typeof(CancelPayment), OperationId = "payments-requests_send_onOrderPaymentReleaseRequested",
        Description = "Cancels a payment that the customer authorized after the order was canceled.")]
    [Message(typeof(CancelPayment), Title = nameof(CancelPayment), Description = CancelPaymentDescription)]
    public void OnOrderPaymentReleaseRequested(CancelPayment command) => throw new NotImplementedException();

    [Channel("payments-requests")]
    [SendOperation(typeof(AuthorizePayment), OperationId = "payments-requests_send_onOrderPaymentRetried",
        Description = "Asks for the order's payment when the order is placed, and again when the customer retries a failed payment.")]
    [Message(typeof(AuthorizePayment), Title = nameof(AuthorizePayment), Description = AuthorizePaymentDescription)]
    public void OnOrderPaymentRetried(AuthorizePayment command) => throw new NotImplementedException();

    [Channel("payments-requests")]
    [SendOperation(typeof(AuthorizePayment), OperationId = "payments-requests_send_onOrderPlaced",
        Description = "Asks for the order's payment when the order is placed, and again when the customer retries a failed payment.")]
    [Message(typeof(AuthorizePayment), Title = nameof(AuthorizePayment), Description = AuthorizePaymentDescription)]
    public void OnOrderPlaced(AuthorizePayment command) => throw new NotImplementedException();

    private const string AuthorizePaymentDescription =
        "Asks for a payment of the amount. The payment waits until the customer authorizes it on the payment provider's page.";

    private const string CancelPaymentDescription =
        "Cancels an authorized payment before the customer is charged.";
}

[AsyncApi("orders")]
public class ShipmentsRequestsMessageHandlers
{
    [Channel("shipments-requests")]
    [SendOperation(typeof(ReleaseStock), OperationId = "shipments-requests_send_onOrderCanceled",
        Description = "Puts the products back on sale when the order is canceled.")]
    [Message(typeof(ReleaseStock), Title = nameof(ReleaseStock), Description = ReleaseStockDescription)]
    public void OnOrderCanceled(ReleaseStock command) => throw new NotImplementedException();

    [Channel("shipments-requests")]
    [SendOperation(typeof(RequestFulfillment), OperationId = "shipments-requests_send_onOrderConfirmed",
        Description = "Asks the warehouse to send the products when the order is confirmed.")]
    [Message(typeof(RequestFulfillment), Title = nameof(RequestFulfillment), Description = "Asks the fulfillment service to pick, pack and send the products that are set aside.")]
    public void OnOrderConfirmed(RequestFulfillment command) => throw new NotImplementedException();

    [Channel("shipments-requests")]
    [SendOperation(typeof(ReserveStock), OperationId = "shipments-requests_send_onOrderPlaced",
        Description = "Asks the warehouse to set aside the order's products when the order is placed.")]
    [Message(typeof(ReserveStock), Title = nameof(ReserveStock), Description = "Asks the warehouse to set aside the products, so that nobody else can buy them.")]
    public void OnOrderPlaced(ReserveStock command) => throw new NotImplementedException();

    [Channel("shipments-requests")]
    [SendOperation(typeof(ReleaseStock), OperationId = "shipments-requests_send_onOrderStockReleaseRequested",
        Description = "Puts back on sale the products reserved after the order was canceled.")]
    [Message(typeof(ReleaseStock), Title = nameof(ReleaseStock), Description = ReleaseStockDescription)]
    public void OnOrderStockReleaseRequested(ReleaseStock command) => throw new NotImplementedException();

    private const string ReleaseStockDescription =
        "Puts the products that are set aside back on sale.";
}
