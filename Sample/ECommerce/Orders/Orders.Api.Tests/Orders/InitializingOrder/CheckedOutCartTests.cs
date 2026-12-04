using Orders.Messaging;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;

namespace Orders.Api.Tests.Orders.InitializingOrder;

public class CheckedOutCartTests(OrdersApi api)
{
    private readonly OrderIds orderIds = new();
    private readonly Guid orderId = Guid.CreateVersion7();
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Guid productId = Guid.CreateVersion7();

    [Fact]
    public Task CheckedOutCart_StartsAnOrder() =>
        api.Given(
                orderIds.NextIs(orderId),
                Publish(new ShoppingCartCheckedOut(
                    $"urn:ecommerce:cart:{customerId}-1",
                    customerId,
                    [new ShoppingCartCheckedOut.PricedProductItem(new ShoppingCartCheckedOut.ProductItem(productId, 2), 50)],
                    100,
                    DateTimeOffset.UtcNow
                ))
            )
            .When(Get($"/api/Orders/{orderId}"))
            .Then([
                ExpectResponse(OK, Body(new
                {
                    id = orderId,
                    clientId = customerId,
                    productItems = new[] { new { productId, quantity = 2, unitPrice = 50 } },
                    totalPrice = 100
                }))
            ], TestContext.Current.CancellationToken);
}
