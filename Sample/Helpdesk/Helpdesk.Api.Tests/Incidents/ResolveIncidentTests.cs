using System.Text.Json;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GetIncidentDetails;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class ResolveIncidentTests(ApiSpecification<Program> api): IClassFixture<ApiSpecification<Program>>
{
    private readonly Guid customerId = Guid.NewGuid();
    private readonly Guid agentId = Guid.NewGuid();

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ResolvingAnIncident_Succeeds() =>
        api.Given(LoggedIncident(customerId))
            .When(ResolveIncident(agentId, ResolutionType.Permanent, 1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAResolvedIncident_ShowsItResolved() =>
        api.Given(LoggedIncident(customerId), ResolveIncident(agentId, ResolutionType.Permanent, 1))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        CustomerId = customerId,
                        Status = IncidentStatus.Resolved,
                        Notes = Array.Empty<IncidentNote>(),
                        Category = (IncidentCategory?)null,
                        Priority = (IncidentPriority?)null,
                        AgentId = (Guid?)null,
                        Version = 2
                    }),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        var requestedId = Guid.Parse(response.RequestMessage!.RequestUri!.Segments.Last());
                        body.RootElement.GetProperty("id").GetGuid().ShouldBe(requestedId);
                    }))
            ], TestContext.Current.CancellationToken);
}
