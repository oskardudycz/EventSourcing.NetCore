using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;

namespace Payments.Api.Tests;

public class HealthTests(PaymentsApi api)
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
