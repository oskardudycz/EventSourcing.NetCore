using Ogooreck.API;
using Orders.Messaging;
using Payments.Messaging;
using Shipments.Messaging;
using static Ogooreck.API.ApiSpecification;
using SandboxPaymentGateway = Payments.Sandbox.SandboxPaymentGateway;
using SandboxWarehouse = Shipments.Sandbox.SandboxWarehouse;

namespace ECommerce.Tests.Purchase;

public static class ShoppingCartRequests
{
    public static TestStep AddProductItem(Guid customerId, Guid productId, int quantity) =>
        Post($"/customers/{customerId}/shopping-carts/current/product-items", new { productId, quantity });

    public static TestStep CheckOut(Guid customerId, string ifMatch) =>
        Post($"/customers/{customerId}/shopping-carts/current/checkout",
            new RequestOptions { Headers = [("If-Match", ifMatch)] });

    public static TestStep AddToCartOnPage(Guid customerId, Guid productId, int quantity) =>
        Post($"/shop/customers/{customerId}/cart/items",
            new FormUrlEncodedContent([
                new KeyValuePair<string, string>("productId", productId.ToString()),
                new KeyValuePair<string, string>("quantity", quantity.ToString())
            ]));
}

public static class OrderRequests
{
    public static TestStep GetOrders(Guid customerId) =>
        Get($"/customers/{customerId}/orders");

    public static TestStep OrdersPage(Guid customerId) =>
        Get($"/shop/customers/{customerId}/orders");

    public static TestStep OrderPage(Guid customerId, OrderId orderId) =>
        Get($"/shop/customers/{customerId}/orders/{orderId.Tail}");

    public static TestStep GetOrderStatus(Guid customerId, OrderId orderId) =>
        Get($"/customers/{customerId}/orders/{orderId.Tail}");

    public static TestStep CancelOrder(Guid customerId, OrderId orderId) =>
        Post($"/customers/{customerId}/orders/{orderId.Tail}/cancel");

    public static TestStep RetryOrderPayment(Guid customerId, OrderId orderId) =>
        Post($"/customers/{customerId}/orders/{orderId.Tail}/retry-payment");

    public static TestStep PayNow(Guid customerId, OrderId orderId, PaymentId paymentId) =>
        Post($"/customers/{customerId}/orders/{orderId.Tail}/payments/{paymentId.Tail}/checkout-session");
}

public static class PaymentRequests
{
    public const string SandboxPayments = "/sandbox/payments";

    public static TestStep ProviderRefusesEverythingAfterAuthorizing(PaymentId paymentId) =>
        SwitchPaymentFault(paymentId, SandboxPaymentGateway.Fault.RefuseEverythingAfterAuthorizing, true);

    public static TestStep ProviderRefusesTheFirstCaptureOf(PaymentId paymentId) =>
        SwitchPaymentFault(paymentId, SandboxPaymentGateway.Fault.RefuseTheFirstCapture, true);

    public static TestStep SwitchPaymentFault(PaymentId paymentId, SandboxPaymentGateway.Fault fault, bool on) =>
        Post($"{SandboxPayments}/{paymentId.Tail}/faults/{fault}", Form("on", on));

    private static FormUrlEncodedContent Form(string name, bool value) =>
        new([new KeyValuePair<string, string>(name, value ? "true" : "false")]);
}

public static class ShipmentRequests
{
    public const string Warehouse = "/sandbox/warehouse";
    public const string Carrier = SandboxWarehouse.Carrier;
    public const string TrackingNumber = "SBX0123456789";

    public static TestStep MarkInStock(Guid productId, bool inStock) =>
        Post($"{Warehouse}/products/{productId}/stock", Form("inStock", inStock));

    public static TestStep WarehouseIsOutOf(Guid productId) =>
        MarkInStock(productId, false);

    public static TestStep WarehouseSendsThePackage(ShipmentId shipmentId) =>
        Publish(new ConfirmPackageSent(shipmentId.Value, Carrier, TrackingNumber, null));

    public static TestStep WarehouseRejectsTheRequest(ShipmentId shipmentId) =>
        Publish(new RejectFulfillment(shipmentId.Value, null));

    public static TestStep WarehouseDeliversThePackage(ShipmentId shipmentId) =>
        Publish(new DeliverPackage(shipmentId.Value, null));

    private static FormUrlEncodedContent Form(string name, bool value) =>
        new([new KeyValuePair<string, string>(name, value ? "true" : "false")]);
}
