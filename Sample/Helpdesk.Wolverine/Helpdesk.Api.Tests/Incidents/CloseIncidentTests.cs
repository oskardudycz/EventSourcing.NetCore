using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GettingDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class CloseIncidentTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Guid agentId = Guid.CreateVersion7();

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ClosingAnAcknowledgedIncident_Succeeds() =>
        api.Given(AcknowledgedIncident(customerId, agentId))
            .When(CloseIncident(agentId, 3))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAClosedIncident_ShowsItClosed() =>
        api.Given(AcknowledgedIncident(customerId, agentId), CloseIncident(agentId, 3))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Closed, [], null, null, null, 4)))
            ], TestContext.Current.CancellationToken);
}
