using Bogus.DataSets;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.GettingDetails;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class RecordCustomerResponseToIncidentTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Guid respondingCustomerId = Guid.CreateVersion7();
    private readonly string content = new Lorem().Sentence();

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task RecordingACustomerResponse_Succeeds() =>
        api.Given(LoggedIncident(customerId))
            .When(RecordCustomerResponse(respondingCustomerId, content, 1))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Category", "Acceptance")]
    public Task ReadingAnIncidentWithACustomerResponse_ShowsTheResponse() =>
        api.Given(LoggedIncident(customerId), RecordCustomerResponse(respondingCustomerId, content, 1))
            .When(GetIncident())
            .Then([
                ExpectResponse(OK,
                    Body(ctx => new IncidentDetails(ctx.CreatedId<Guid>(), customerId, IncidentStatus.Pending,
                        [new IncidentNote(IncidentNoteType.FromCustomer, respondingCustomerId, content, true)], null, null, null, 2)))
            ], TestContext.Current.CancellationToken);
}
