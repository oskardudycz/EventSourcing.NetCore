using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GetIncidentDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class LogIncidentsTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.NewGuid();
    private readonly Contact contact = new(ContactChannel.Email, EmailAddress: "customer@example.com");
    private const string Description = "The customer cannot connect.";

    [Fact]
    public Task LoggingAnIncident_ReturnsItsLocation() =>
        api.Given()
            .When(LogIncident(customerId, contact, Description))
            .Then([
                ExpectResponse(Created,
                    Location(location => location.StartsWith("/api/incidents/", StringComparison.Ordinal)))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task ReadingALoggedIncident_ShowsItPending() =>
        api.Given(LoggedIncident(customerId))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Pending, [], null, null, null, 1)))
            ], TestContext.Current.CancellationToken);
}
