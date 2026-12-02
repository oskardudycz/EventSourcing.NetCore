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

public class RecordCustomerResponseToIncidentTests(HelpdeskApi api): IClassFixture<HelpdeskApi>
{
    private readonly Guid customerId = Guid.NewGuid();
    private readonly Guid agentId = Guid.NewGuid();
    private const string Content = "The connection is stable.";

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task RecordingACustomerResponse_Succeeds() =>
        api.Given(LoggedIncident(customerId))
            .When(RecordCustomerResponse(customerId, Content, 1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAnIncidentWithACustomerResponse_ShowsTheResponse() =>
        api.Given(LoggedIncident(customerId), RecordCustomerResponse(customerId, Content, 1))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(new
                    {
                        CustomerId = customerId,
                        Status = IncidentStatus.Pending,
                        Notes = new IncidentNote[] { new IncidentNote(IncidentNoteType.FromCustomer, customerId, Content, true) },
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
                    }))
            ], TestContext.Current.CancellationToken);
}
