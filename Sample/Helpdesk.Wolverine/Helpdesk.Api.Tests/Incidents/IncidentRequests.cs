using System.Net.Http.Json;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.AcknowledgingResolution;
using Helpdesk.Api.Incidents.AssigningAgent;
using Helpdesk.Api.Incidents.Categorising;
using Helpdesk.Api.Incidents.Closing;
using Helpdesk.Api.Incidents.Logging;
using Helpdesk.Api.Incidents.Prioritising;
using Helpdesk.Api.Incidents.RecordingAgentResponse;
using Helpdesk.Api.Incidents.RecordingCustomerResponse;
using Helpdesk.Api.Incidents.ResolutionBatch;
using Helpdesk.Api.Incidents.Resolving;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public static class IncidentRequests
{
    public static TestStep LogIncident(Guid customerId, Contact contact, string description,
        Action<Guid>? created = null) =>
        Request(async (client, ctx) =>
        {
            var response = await client.PostAsJsonAsync($"/api/customers/{customerId}/incidents",
                new LogIncident(customerId, contact, description), ctx.CancellationToken);
            if (response.IsSuccessStatusCode)
                created?.Invoke(response.GetCreatedId<Guid>());

            return response;
        });

    public static TestStep GetIncident() =>
        Get(ctx => $"/api/incidents/{ctx.CreatedId<Guid>()}");

    public static TestStep AssignAgent(Guid agentId, int version) =>
        PostToIncident(id => $"/api/agents/{agentId}/incidents/{id}/assign",
            id => new AssignAgentToIncident(id, version));

    public static TestStep CategoriseIncident(Guid agentId, IncidentCategory category, int version) =>
        PostToIncident(id => $"/api/agents/{agentId}/incidents/{id}/category",
            id => new CategoriseIncident(id, category, version));

    public static TestStep PrioritiseIncident(Guid agentId, IncidentPriority priority, int version) =>
        PostToIncident(id => $"/api/agents/{agentId}/incidents/{id}/priority",
            id => new PrioritiseIncident(id, agentId, priority, version));

    public static TestStep RecordAgentResponse(Guid agentId, string content, bool visibleToCustomer, int version) =>
        PostToIncident(id => $"/api/agents/{agentId}/incidents/{id}/responses",
            id => new RecordAgentResponseToIncident(id, agentId, content, visibleToCustomer, version));

    public static TestStep RecordCustomerResponse(Guid customerId, string content, int version) =>
        PostToIncident(id => $"/api/customers/{customerId}/incidents/{id}/responses",
            id => new RecordCustomerResponseToIncident(id, customerId, content, version));

    public static TestStep ResolveIncident(Guid agentId, ResolutionType resolution, int version) =>
        PostToIncident(id => $"/api/agents/{agentId}/incidents/{id}/resolve",
            id => new ResolveIncident(id, agentId, resolution, version));

    public static TestStep AcknowledgeIncident(Guid customerId, int version) =>
        PostToIncident(id => $"/api/customers/{customerId}/incidents/{id}/acknowledge",
            id => new AcknowledgeResolution(id, customerId, version));

    public static TestStep CloseIncident(Guid agentId, int version) =>
        PostToIncident(id => $"/api/agents/{agentId}/incidents/{id}/close",
            id => new CloseIncident(id, version));

    public static TestStep InitiateBatchResolution(Guid agentId, List<Guid> incidentIds, ResolutionType resolution,
        Action<Guid>? created = null) =>
        Request(async (client, ctx) =>
        {
            var response = await client.PostAsJsonAsync($"/api/agents/{agentId}/incidents/resolve",
                new InitiateIncidentsBatchResolution(incidentIds, agentId, resolution), ctx.CancellationToken);
            if (response.IsSuccessStatusCode)
                created?.Invoke(Guid.Parse(response.Headers.Location!.OriginalString.Split('?')[0].Split('/')[^1]));

            return response;
        });

    public static TestStep GetBatchResolution(Func<Guid> batchId) =>
        Get(_ => $"/api/incidents/resolution/{batchId()}");

    public static TestStep GetCreatedLocation() =>
        Get(ctx => ctx.Responses[^1].Headers.Location!.OriginalString);

    private static TestStep PostToIncident(Func<Guid, string> path, Func<Guid, object> body) =>
        Request((client, ctx) =>
        {
            var incidentId = ctx.CreatedId<Guid>();
            return client.PostAsJsonAsync(path(incidentId), body(incidentId), ctx.CancellationToken);
        });
}
