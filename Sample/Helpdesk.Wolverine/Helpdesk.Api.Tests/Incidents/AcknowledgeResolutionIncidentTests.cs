using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GettingDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class AcknowledgeResolutionIncidentTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Guid agentId = Guid.CreateVersion7();

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task AcknowledgingAResolution_Succeeds() =>
        api.Given(ResolvedIncident(customerId, agentId))
            .When(AcknowledgeIncident(customerId, 2))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAnAcknowledgedIncident_ShowsTheAcknowledgement() =>
        api.Given(ResolvedIncident(customerId, agentId), AcknowledgeIncident(customerId, 2))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.ResolutionAcknowledgedByCustomer, [], null, null, null, 3)))
            ], TestContext.Current.CancellationToken);
}
