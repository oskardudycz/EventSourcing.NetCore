using Bogus;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GettingDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class ResolveIncidentTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Guid agentId = Guid.CreateVersion7();
    private readonly ResolutionType resolutionType = new Faker().PickRandom<ResolutionType>();

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ResolvingAnIncident_Succeeds() =>
        api.Given(LoggedIncident(customerId))
            .When(ResolveIncident(agentId, resolutionType, 1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAResolvedIncident_ShowsItResolved() =>
        api.Given(LoggedIncident(customerId), ResolveIncident(agentId, resolutionType, 1))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Resolved, [],
                        null, null, null, 2)))
            ], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ResolvingAResolvedIncident_Succeeds() =>
        api.Given(LoggedIncident(customerId), ResolveIncident(agentId, resolutionType, 1))
            .When(ResolveIncident(agentId, resolutionType, 2))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAnIncidentResolvedTwice_ShowsItResolvedOnce() =>
        api.Given(
                LoggedIncident(customerId),
                ResolveIncident(agentId, resolutionType, 1),
                ResolveIncident(agentId, resolutionType, 2)
            )
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Resolved, [],
                        null, null, null, 2)))
            ], TestContext.Current.CancellationToken);
}
