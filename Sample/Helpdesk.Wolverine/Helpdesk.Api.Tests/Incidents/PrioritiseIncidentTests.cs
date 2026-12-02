using Bogus;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GettingDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class PrioritiseIncidentTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Guid agentId = Guid.CreateVersion7();
    private readonly IncidentPriority priority = new Faker().PickRandom<IncidentPriority>();

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task PrioritisingAnIncident_Succeeds() =>
        api.Given(LoggedIncident(customerId))
            .When(PrioritiseIncident(agentId, priority, 1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAPrioritisedIncident_ShowsThePriority() =>
        api.Given(LoggedIncident(customerId), PrioritiseIncident(agentId, priority, 1))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Pending, [], null, priority, null, 2)))
            ], TestContext.Current.CancellationToken);
}
