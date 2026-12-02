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

public class AssignAgentToIncidentTests(ApiSpecification<Program> api): IClassFixture<ApiSpecification<Program>>
{
    private readonly Guid customerId = Guid.NewGuid();
    private readonly Guid agentId = Guid.NewGuid();

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task AssigningAnAgent_Succeeds() =>
        api.Given(LoggedIncident(customerId))
            .When(AssignAgent(agentId, 1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAnAssignedIncident_ShowsTheAgent() =>
        api.Given(LoggedIncident(customerId), AssignAgent(agentId, 1))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        CustomerId = customerId,
                        Status = IncidentStatus.Pending,
                        Notes = Array.Empty<IncidentNote>(),
                        Category = (IncidentCategory?)null,
                        Priority = (IncidentPriority?)null,
                        AgentId = (Guid?)agentId,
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
