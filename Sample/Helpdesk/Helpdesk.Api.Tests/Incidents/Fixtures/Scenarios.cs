using Helpdesk.Api.Incidents;
using Ogooreck.API;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents.Fixtures;

public static class Scenarios
{
    public static TestStep[] LoggedIncident(Guid customerId) =>
    [
        LogIncident(customerId, new Contact(ContactChannel.Email, EmailAddress: "customer@example.com"),
            "The customer cannot connect.")
    ];

    public static TestStep[] ResolvedIncident(Guid customerId, Guid agentId) =>
        Scenario(LoggedIncident(customerId), ResolveIncident(agentId, ResolutionType.Permanent, 1));

    public static TestStep[] AcknowledgedIncident(Guid customerId, Guid agentId) =>
        Scenario(ResolvedIncident(customerId, agentId), AcknowledgeIncident(customerId, 2));
}
