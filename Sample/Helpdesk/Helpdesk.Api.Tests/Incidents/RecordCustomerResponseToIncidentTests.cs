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

public class RecordCustomerResponseToIncidentTests(ApiSpecification<Program> api): IClassFixture<ApiSpecification<Program>>
{
    private readonly Guid customerId = Guid.NewGuid();
    private readonly Guid agentId = Guid.NewGuid();
    private const string content = "The connection is stable.";

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task RecordingACustomerResponse_Succeeds() =>
        api.Given(LoggedIncident(customerId))
            .When(RecordCustomerResponse(customerId, content, 1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAnIncidentWithACustomerResponse_ShowsTheResponse() =>
        api.Given(LoggedIncident(customerId), RecordCustomerResponse(customerId, content, 1))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        CustomerId = customerId,
                        Status = IncidentStatus.Pending,
                        Notes = new IncidentNote[] { new IncidentNote(IncidentNoteType.FromCustomer, customerId, content, true) },
                        Category = (IncidentCategory?)null,
                        Priority = (IncidentPriority?)null,
                        AgentId = (Guid?)null,
                        Version = 2
                    }),
                    Satisfying(async response =>
                    {
                        using var body = JsonDocument.Parse(
                            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
                        var requestedId = Guid.Parse(response.RequestMessage!.RequestUri!.Segments.Last());
                        body.RootElement.GetProperty("id").GetGuid().ShouldBe(requestedId);
                        var note = body.RootElement.GetProperty("notes")[0];
                        note.EnumerateObject().Select(property => property.Name).ShouldBe(
                            ["type", "from", "content", "visibleToCustomer"], ignoreOrder: true);
                        note.GetProperty("type").GetString().ShouldBe(nameof(IncidentNoteType.FromCustomer));
                    }))
            ], TestContext.Current.CancellationToken);
}
