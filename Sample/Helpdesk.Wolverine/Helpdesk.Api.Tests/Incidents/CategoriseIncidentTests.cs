using Bogus;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GettingDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class CategoriseIncidentTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Guid agentId = Guid.CreateVersion7();
    private readonly IncidentCategory category = new Faker().PickRandom<IncidentCategory>();

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task CategorisingAnIncident_Succeeds() =>
        api.Given(LoggedIncident(customerId))
            .When(CategoriseIncident(agentId, category, 1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingACategorisedIncident_ShowsTheCategory() =>
        api.Given(LoggedIncident(customerId), CategoriseIncident(agentId, category, 1))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Pending, [], category, null, null, 2)))
            ], TestContext.Current.CancellationToken);
}
