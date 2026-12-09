using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using DemoProducts = Carts.CurrentShoppingCarts.DemoProducts;

namespace ECommerce.Tests.Shop;

public class GatewayTests(ECommerceApps apps)
{
    private readonly GatewayApi gateway = apps.Gateway;
    private readonly Shopper marty = new("Marty McFly");
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    [Fact]
    public Task AShopperLoggedInOnTheCartPagesSeesTheirOrdersThroughTheGateway() =>
        gateway.Given(
                marty.LogsIn(),
                Shopper.AddsToCart(DemoProducts.All()[0].Id),
                Shopper.ChecksOut())
            .When(Shopper.OpensTheOrderPage())
            .Then([ExpectResponse(OK, HtmlContaining("Order status", "Marty McFly"))], ct);

    [Theory]
    [InlineData("/shop/login", "<h1>Log in</h1>")]
    [InlineData("/shop/customers/7d3e5a1c-0f0e-4c41-9d1b-0f6c1a2b3c4d/products", "<h1>Products</h1>")]
    [InlineData("/shop/customers/7d3e5a1c-0f0e-4c41-9d1b-0f6c1a2b3c4d/cart", "<h1>Cart</h1>")]
    [InlineData("/shop/customers/7d3e5a1c-0f0e-4c41-9d1b-0f6c1a2b3c4d/orders", "<h1>Orders</h1>")]
    [InlineData("/sandbox/payments", "<title>Payments · Sandbox</title>")]
    [InlineData("/sandbox/warehouse", "<title>Warehouse · Sandbox</title>")]
    public Task TheGatewaySendsOrderPagesToOrdersAndCartPagesToCarts(string page, string content) =>
        gateway.Given()
            .When(Get(page))
            .Then([ExpectResponse(OK, HtmlContaining(content))], ct);
}
