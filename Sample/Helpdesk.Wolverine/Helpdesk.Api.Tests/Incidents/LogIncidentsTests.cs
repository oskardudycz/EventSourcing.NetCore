using Bogus.DataSets;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GettingDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class LogIncidentsTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Contact contact = RandomContact();
    private readonly string incidentDescription = new Lorem().Sentence();

    [Fact]
    public Task LoggingAnIncident_ReturnsItsLocation() =>
        api.Given()
            .When(LogIncident(customerId, contact, incidentDescription))
            .Then([
                ExpectResponse(Created,
                    Location(location => location.StartsWith("/api/incidents/", StringComparison.Ordinal)))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task ReadingALoggedIncident_ShowsItPending() =>
        api.Given(LogIncident(customerId, contact, incidentDescription))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Pending, [],
                        null, null, null, 1)))
            ], TestContext.Current.CancellationToken);
}
