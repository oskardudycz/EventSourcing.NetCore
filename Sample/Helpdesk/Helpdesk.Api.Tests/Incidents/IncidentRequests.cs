using Helpdesk.Api.Incidents;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public static class IncidentRequests
{
    public static TestStep LogIncident(Guid customerId, Contact contact, string description) =>
        Post($"/api/customers/{customerId}/incidents/", new LogIncidentRequest(contact, description));

    public static TestStep GetIncident() =>
        Get(ctx => $"/api/incidents/{ctx.CreatedId<Guid>()}");

    public static TestStep AssignAgent(Guid agentId, long version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/assign", IfMatch(version));

    public static TestStep CategoriseIncident(Guid agentId, IncidentCategory category, long version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/category",
            new CategoriseIncidentRequest(category), IfMatch(version));

    public static TestStep PrioritiseIncident(Guid agentId, IncidentPriority priority, long version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/priority",
            new PrioritiseIncidentRequest(priority), IfMatch(version));

    public static TestStep RecordAgentResponse(Guid agentId, string content, bool visibleToCustomer, long version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/responses",
            new RecordAgentResponseToIncidentRequest(content, visibleToCustomer), IfMatch(version));

    public static TestStep RecordCustomerResponse(Guid customerId, string content, long version) =>
        Post(ctx => $"/api/customers/{customerId}/incidents/{ctx.CreatedId<Guid>()}/responses",
            new RecordCustomerResponseToIncidentRequest(content), IfMatch(version));

    public static TestStep ResolveIncident(Guid agentId, ResolutionType resolution, long version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/resolve",
            new ResolveIncidentRequest(resolution), IfMatch(version));

    public static TestStep AcknowledgeIncident(Guid customerId, long version) =>
        Post(ctx => $"/api/customers/{customerId}/incidents/{ctx.CreatedId<Guid>()}/acknowledge", IfMatch(version));

    public static TestStep CloseIncident(Guid agentId, long version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/close", IfMatch(version));

    private static RequestOptions IfMatch(long version) =>
        new() { Headers = [("If-Match", WeakETag(version))] };
}
