using System.Text.Json;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GetIncidentDetails;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class LogIncidentsTests(ApiSpecification<Program> api): IClassFixture<ApiSpecification<Program>>
{
    private readonly Guid customerId = Guid.NewGuid();
    private readonly Contact contact = new(ContactChannel.Email, EmailAddress: "customer@example.com");
    private const string description = "The customer cannot connect.";

    [Fact]
    public Task LoggingAnIncident_ReturnsItsLocation() =>
        api.Given()
            .When(LogIncident(customerId, contact, description))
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
                        body.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(
                            ["id", "customerId", "status", "notes", "category", "priority", "agentId", "version"],
                            ignoreOrder: true);
                        body.RootElement.GetProperty("status").GetString().ShouldBe(nameof(IncidentStatus.Pending));
                    }))
            ], TestContext.Current.CancellationToken);
}
