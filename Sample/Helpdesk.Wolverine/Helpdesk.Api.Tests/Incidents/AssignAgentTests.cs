using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GettingDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class AssignAgentToIncidentTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Guid agentId = Guid.CreateVersion7();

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
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Pending, [], null, null, agentId, 2)))
            ], TestContext.Current.CancellationToken);
}
