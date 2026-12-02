using Ogooreck.API;
using Orders.Messaging;
using static Ogooreck.API.ApiSpecification;

namespace Orders.Api.Tests.CustomerOrders;

public static class OrderRequests
{
    public static TestStep GetOrders(Guid customerId) =>
        Get($"/customers/{customerId}/orders");

    public static TestStep GetOrderStatus(Guid customerId, OrderId orderId) =>
        Get($"/customers/{customerId}/orders/{orderId.Tail}");

    public static TestStep GetOrderStatus(Guid customerId, OrderId orderId, string seenETag) =>
        Get($"/customers/{customerId}/orders/{orderId.Tail}", new() { Headers = [("If-None-Match", seenETag)] });

    public static TestStep CancelOrder(Guid customerId, OrderId orderId) =>
        Post($"/customers/{customerId}/orders/{orderId.Tail}/cancel");

    public static TestStep RetryOrderPayment(Guid customerId, OrderId orderId) =>
        Post($"/customers/{customerId}/orders/{orderId.Tail}/retry-payment");

    public static TestStep PayNow(Guid customerId, OrderId orderId, PaymentId paymentId) =>
        Post($"/customers/{customerId}/orders/{orderId.Tail}/payments/{paymentId.Tail}/checkout-session");

    public static TestStep OrdersPage(Guid customerId) =>
        Get($"/shop/customers/{customerId}/orders");

    public static TestStep OrderPageNewerThan(Guid customerId, OrderId orderId, string seenETag) =>
        Get($"/shop/customers/{customerId}/orders/{orderId.Tail}",
            new() { Headers = [("HX-Request", "true"), ("If-None-Match", seenETag)] });

    public static TestStep OrderPage(Guid customerId, OrderId orderId) =>
        Get($"/shop/customers/{customerId}/orders/{orderId.Tail}");

    public static TestStep CancelOrderOnPage(Guid customerId, OrderId orderId) =>
        Post($"/shop/customers/{customerId}/orders/{orderId.Tail}/cancel");

    public static TestStep RetryOrderPaymentOnPage(Guid customerId, OrderId orderId) =>
        Post($"/shop/customers/{customerId}/orders/{orderId.Tail}/retry-payment");
}
