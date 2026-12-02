using Core.Testing;
using Ogooreck.API;
using Shipments.Packages.Events.External;
using Shipments.Products;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Shipments.Api.Tests.Packages.PackageRequests;

namespace Shipments.Api.Tests.Packages;

public class SendPackageTests(TestWebApplicationFactory<Program> fixture): IClassFixture<TestWebApplicationFactory<Program>>, IDisposable
{
    [Fact]
    [Trait("Category", "Acceptance")]
    public Task SendingAPackage_ReturnsItsLocationAndPublishesItsContents() =>
        API
            .Given()
            .When(SendPackage(OrderId, ProductItems))
            .Then([
                ExpectResponse(
                    Created,
                    Location(location => location.StartsWith("/api/Shipments/", StringComparison.Ordinal)),
                    Satisfying(response => fixture.ShouldPublishInternalEventOfType<PackageWasSent>(@event =>
                        @event.PackageId == response.GetCreatedId<Guid>() &&
                        @event.OrderId == OrderId &&
                        @event.SentAt > TimeBeforeSending &&
                        @event.ProductItems.Count == ProductItems.Count &&
                        @event.ProductItems.All(item => ProductItems.Exists(expected =>
                            expected.ProductId == item.ProductId && expected.Quantity == item.Quantity))))
                )
            ], TestContext.Current.CancellationToken);

    private readonly Guid OrderId = Guid.CreateVersion7();

    private readonly DateTime TimeBeforeSending = DateTime.UtcNow;

    private readonly List<ProductItem> ProductItems = [
        new ProductItem
        {
            ProductId = Guid.CreateVersion7(),
            Quantity = 10
        },
        new ProductItem
        {
            ProductId = Guid.CreateVersion7(),
            Quantity = 3
        }
    ];

    private readonly ApiSpecification<Program> API = ApiSpecification.For<Program>(_ => fixture);

    public void Dispose() =>
        API.Dispose();
}
