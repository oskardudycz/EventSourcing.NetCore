using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;

namespace Orders.Api.Tests;

public class HealthTests(OrdersApi api)
{
    [Fact]
    public Task AStartedAppIsReady() =>
        api.Given()
            .When(Get("/healthz/ready"))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    public Task AStartedAppIsAlive() =>
        api.Given()
            .When(Get("/healthz/live"))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);
}
