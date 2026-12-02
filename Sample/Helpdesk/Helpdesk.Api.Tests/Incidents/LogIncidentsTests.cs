using System.Text.Json;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GetIncidentDetails;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class LogIncidentsTests(HelpdeskApi api): IClassFixture<HelpdeskApi>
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
                    Body(new
                    {
                        CustomerId = customerId,
                        Status = IncidentStatus.Pending,
                        Notes = Array.Empty<IncidentNote>(),
                        Category = (IncidentCategory?)null,
                        Priority = (IncidentPriority?)null,
                        AgentId = (Guid?)null,
                        Version = 1
                    }),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        var requestedId = Guid.Parse(response.RequestMessage!.RequestUri!.Segments.Last());
                        body.RootElement.GetProperty("id").GetGuid().ShouldBe(requestedId);
                    }))
            ], TestContext.Current.CancellationToken);
}
