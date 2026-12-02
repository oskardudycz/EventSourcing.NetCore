using Core.Testing;
using Ogooreck.API;
using Orders.Api.Requests.Carts;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Orders.Api.Tests.Orders.OrderRequests;

namespace Orders.Api.Tests.Orders.InitializingOrder;

public class InitializeOrderTests: IDisposable
{
    private readonly ApiSpecification<Program> api = For<Program>(_ => new TestWebApplicationFactory<Program>())
        .Use(EventStore.Marten);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task InitializingAnOrder_ReturnsItsLocationAndVersion() =>
        api.Given()
            .When(InitializeOrder(new InitOrderRequest(clientId, productItems, TotalPrice)))
            .Then([
                ExpectResponse(
                    Created,
                    Location(location => location.StartsWith("/api/Orders/", StringComparison.Ordinal)),
                    ETag(WeakETag(1))
                )
            ], TestContext.Current.CancellationToken);

    private readonly Guid clientId = Guid.CreateVersion7();

    private readonly List<PricedProductItemRequest> productItems = [
        new PricedProductItemRequest
        {
            ProductId = Guid.CreateVersion7(),
            Quantity = 10,
            UnitPrice = 3
        },
        new PricedProductItemRequest
        {
            ProductId = Guid.CreateVersion7(),
            Quantity = 3,
            UnitPrice = 7
        }
    ];
    private decimal TotalPrice => productItems.Sum(pi => pi.Quantity!.Value * pi.UnitPrice!.Value);

    public void Dispose() => api.Dispose();
}
