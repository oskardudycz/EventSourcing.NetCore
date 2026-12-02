using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GetIncidentDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class ResolveIncidentTests(HelpdeskApi api)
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
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Resolved, [], null, null, null, 2)))
            ], TestContext.Current.CancellationToken);
}
