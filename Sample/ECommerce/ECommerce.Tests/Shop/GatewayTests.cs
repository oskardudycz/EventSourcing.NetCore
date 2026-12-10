using System.Text.Json.Nodes;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Purchase.OrderRequests;
using static ECommerce.Tests.Purchase.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;
using DemoProducts = Carts.CurrentShoppingCarts.DemoProducts;

namespace ECommerce.Tests.Shop;

public class GatewayTests(ECommerceApps apps)
{
    private readonly GatewayApi gateway = apps.Gateway;
    private readonly Shopper marty = new("Marty McFly");
    private readonly Guid customerId = Guid.NewGuid();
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

    [Fact]
    public Task ReadingTheCartThroughTheGateway_ReachesCarts() =>
        gateway.Given(AddProductItem(customerId, DemoProducts.All()[0].Id, 1))
            .When(Get($"/customers/{customerId}/shopping-carts/current"))
            .Then([ExpectResponse(OK, Body(new { customerId, checkedOut = false }))], ct);

    [Fact]
    public Task ListingOrdersThroughTheGateway_ReachesOrders() =>
        gateway.Given()
            .When(GetOrders(customerId))
            .Then([ExpectResponse(OK, Body(Array.Empty<object>()))], ct);

    [Fact]
    public Task CreatingACheckoutSessionThroughTheGateway_ReachesPayments()
    {
        var paymentTail = Guid.NewGuid().ToString();
        const string referenceId = "urn:ecommerce:order:unknown";

        return gateway.Given()
            .When(Post($"/payments/{paymentTail}/checkout-session",
                new { referenceId, successUrl = "http://localhost/paid", cancelUrl = "http://localhost/canceled" }))
            .Then([
                ExpectError(NotFound,
                    new { detail = $"Payment 'urn:ecommerce:payment:{paymentTail}' for '{referenceId}' was not found" })
            ], ct);
    }

    [Theory]
    [InlineData("/carts/scalar", "/carts/scalar/")]
    [InlineData("/orders/scalar", "/orders/scalar/")]
    [InlineData("/payments/scalar", "/payments/scalar/")]
    [InlineData("/shipments/scalar", "/shipments/scalar/")]
    public Task OpeningTheScalarPageWithoutATrailingSlash_RedirectsToTheTrailingSlash(string page, string target) =>
        gateway.Given()
            .When(Get(page))
            .Then([ExpectResponse(Found, RedirectsTo(target))], ct);

    [Theory]
    [InlineData("/carts/scalar/", "openapi/shopping_carts.json")]
    [InlineData("/orders/scalar/", "openapi/orders.json")]
    [InlineData("/payments/scalar/", "openapi/payments.json")]
    [InlineData("/shipments/scalar/", "asyncapi/shipments.json")]
    public Task OpeningTheScalarPageOfAnAppThroughTheGateway_ShowsItsDocuments(string page, string document) =>
        gateway.Given()
            .When(Get(page))
            .Then([ExpectResponse(OK, HtmlContaining(document))], ct);

    [Theory]
    [InlineData("/carts/openapi/shopping_carts.json")]
    [InlineData("/carts/asyncapi/shopping_carts.json")]
    [InlineData("/orders/openapi/orders.json")]
    [InlineData("/orders/asyncapi/orders.json")]
    [InlineData("/payments/openapi/payments.json")]
    [InlineData("/payments/asyncapi/payments.json")]
    [InlineData("/shipments/asyncapi/shipments.json")]
    public Task ReadingADocumentOfAnAppThroughTheGateway_ReturnsIt(string document) =>
        gateway.Given()
            .When(Get(document))
            .Then([ExpectResponse(OK)], ct);

    [Theory]
    [InlineData("/carts/openapi/shopping_carts.json", "/carts")]
    [InlineData("/orders/openapi/orders.json", "/orders")]
    [InlineData("/payments/openapi/payments.json", "/payments")]
    [InlineData("/shipments/openapi/shipments.json", "/shipments")]
    public Task TheWebApiDocumentReadThroughTheGateway_SendsMessagesToItsApp(string document, string app) =>
        gateway.Given()
            .When(Get(document))
            .Then([
                ExpectResponse(OK, Satisfying(async response =>
                    new Uri(new Uri($"http://localhost:8080{document}"),
                            JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!
                                ["paths"]!["/messages"]!["servers"]![0]!["url"]!.GetValue<string>())
                        .AbsolutePath.ShouldBe($"{app}/")))
            ], ct);

    [Theory]
    [InlineData("/carts/messages")]
    [InlineData("/orders/messages")]
    [InlineData("/payments/messages")]
    [InlineData("/shipments/messages")]
    public Task PublishingAMessageThroughTheGateway_ReachesTheApp(string messages) =>
        gateway.Given()
            .When(Post(messages, new { type = "Unknown", payload = new { } }))
            .Then([ExpectError(BadRequest, new { detail = "The bus doesn't know the message type 'Unknown'" })], ct);
}
