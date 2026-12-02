using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GetIncidentDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class RecordCustomerResponseToIncidentTests(HelpdeskApi api)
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
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Pending, [new IncidentNote(IncidentNoteType.FromCustomer, customerId, Content, true)], null, null, null, 2)))
            ], TestContext.Current.CancellationToken);
}
