using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GetIncidentDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class RecordAgentResponseToIncidentTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.NewGuid();
    private readonly Guid agentId = Guid.NewGuid();
    private const string Content = "The connection is stable.";

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task RecordingAnAgentResponse_Succeeds() =>
        api.Given(LoggedIncident(customerId))
            .When(RecordAgentResponse(agentId, Content, true, 1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAnIncidentWithAnAgentResponse_ShowsTheResponse() =>
        api.Given(LoggedIncident(customerId), RecordAgentResponse(agentId, Content, true, 1))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Pending, [new IncidentNote(IncidentNoteType.FromAgent, agentId, Content, true)], null, null, null, 2)))
            ], TestContext.Current.CancellationToken);
}
