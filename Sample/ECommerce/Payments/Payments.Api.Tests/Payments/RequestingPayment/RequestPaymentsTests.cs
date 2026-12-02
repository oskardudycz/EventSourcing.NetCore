using Core.Testing;
using Ogooreck.API;
using Payments.Api.Requests.Carts;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Payments.Api.Tests.Payments.PaymentRequests;

namespace Payments.Api.Tests.Payments.RequestingPayment;

public class RequestPaymentsTests: IDisposable
{
    private readonly ApiSpecification<Program> api = For<Program>(_ => new TestWebApplicationFactory<Program>())
        .Use(EventStore.Marten);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task RequestingPayment_ReturnsItsLocationAndVersion() =>
        api.Given()
            .When(RequestPayment(new RequestPaymentRequest { OrderId = orderId, Amount = 75m }))
            .Then([
                ExpectResponse(
                    Created,
                    Location(location => location.StartsWith("/api/Payments/", StringComparison.Ordinal)),
                    ETag(WeakETag(1))
                )
            ], TestContext.Current.CancellationToken);

    private readonly Guid orderId = Guid.CreateVersion7();

    public void Dispose() => api.Dispose();
}
