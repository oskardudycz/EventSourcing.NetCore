using Orders.Api.Tests.CustomerOrders;
using Orders.Messaging;
using Orders.Products;
using Xunit;
using static Ogooreck.API.ApiSpecification;
using static Orders.Orders.OrderEvent;

namespace Orders.Api.Tests.Orders.InitializingOrder;

public class CheckedOutCartTests(OrdersApi api)
{
    private static readonly TimeSpan TimeToPay = TimeSpan.FromMinutes(5);

    private readonly Time time = new();
    private readonly OrderIds orderIds = new();
    private readonly Guid orderId = Guid.CreateVersion7();
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Guid productId = Guid.CreateVersion7();

    [Fact]
    public Task CheckedOutCart_StartsAnOrder() =>
        api.Given(orderIds.NextIs(orderId))
            .When(Publish(new ShoppingCartCheckedOut(
                ShoppingCartId.Of(customerId, 1).Value,
                customerId,
                [new ShoppingCartCheckedOut.PricedProductItem(new ShoppingCartCheckedOut.ProductItem(productId, 2), 50)],
                100,
                time.Now
            )))
            .Then([
                ExpectAppended(new OrderInitiated(
                    orderId,
                    customerId,
                    [new PricedProductItem(productId, 2, 50)],
                    100,
                    time.Now,
                    time.Now + TimeToPay
                ))
            ], TestContext.Current.CancellationToken);
}
