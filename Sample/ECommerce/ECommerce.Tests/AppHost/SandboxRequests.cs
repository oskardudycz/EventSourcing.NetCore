using Ogooreck.API;
using Orders.Messaging;
using Payments.Messaging;
using Shipments.Messaging;
using static ECommerce.Tests.Purchase.ShipmentRequests;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests.AppHost;

public static class SandboxRequests
{
    public const string CardThatPays = "4242 4242 4242 4242";

    public static TestStep PaysOnTheSandboxCheckout(Guid customerId, OrderId orderId, PaymentId paymentId) =>
        Post(ctx => ctx.ResponsesOf(HttpMethod.Post,
                    $"/customers/{customerId}/orders/{orderId.Tail}/payments/{paymentId.Tail}/checkout-session")
                .Last().Headers.Location!.OriginalString,
            new FormUrlEncodedContent([new KeyValuePair<string, string>("cardNumber", CardThatPays)]));

    public static TestStep WarehouseSendsThePackageOnTheSandboxPage(ShipmentId shipmentId) =>
        Post($"{Warehouse}/shipments/{shipmentId.Tail}/send");

    public static TestStep WarehouseRejectsTheRequestOnTheSandboxPage(ShipmentId shipmentId) =>
        Post($"{Warehouse}/shipments/{shipmentId.Tail}/reject");
}
