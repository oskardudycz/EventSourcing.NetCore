using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;

namespace Carts.Api.Tests;

public class HealthTests(ApiFixture fixture): ApiTest(fixture)
{
    [Fact]
    public Task AStartedAppIsReady() =>
        API.Given()
            .When(Get("/healthz/ready"))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    public Task AStartedAppIsAlive() =>
        API.Given()
            .When(Get("/healthz/live"))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);
}
