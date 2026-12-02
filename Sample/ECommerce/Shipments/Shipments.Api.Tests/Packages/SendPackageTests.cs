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
        api
            .Given()
            .When(SendPackage(orderId, productItems))
            .Then([
                ExpectResponse(
                    Created,
                    Location(location => location.StartsWith("/api/Shipments/", StringComparison.Ordinal)),
                    Satisfying(response => fixture.ShouldPublishInternalEventOfType<PackageWasSent>(@event =>
                        @event.PackageId == response.GetCreatedId<Guid>() &&
                        @event.OrderId == orderId &&
                        @event.SentAt > timeBeforeSending &&
                        @event.ProductItems.Count == productItems.Count &&
                        @event.ProductItems.All(item => productItems.Exists(expected =>
                            expected.ProductId == item.ProductId && expected.Quantity == item.Quantity))))
                )
            ], TestContext.Current.CancellationToken);

    private readonly Guid orderId = Guid.CreateVersion7();

    private readonly DateTime timeBeforeSending = DateTime.UtcNow;

    private readonly List<ProductItem> productItems = [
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

    private readonly ApiSpecification<Program> api = ApiSpecification.For<Program>(_ => fixture);

    public void Dispose() =>
        api.Dispose();
}
