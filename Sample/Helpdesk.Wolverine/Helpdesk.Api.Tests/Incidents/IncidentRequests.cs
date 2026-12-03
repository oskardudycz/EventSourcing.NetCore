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
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/assign",
            ctx => new AssignAgentToIncident(ctx.CreatedId<Guid>(), version));

    public static TestStep CategoriseIncident(Guid agentId, IncidentCategory category, int version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/category",
            ctx => new CategoriseIncident(ctx.CreatedId<Guid>(), category, version));

    public static TestStep PrioritiseIncident(Guid agentId, IncidentPriority priority, int version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/priority",
            ctx => new PrioritiseIncident(ctx.CreatedId<Guid>(), agentId, priority, version));

    public static TestStep RecordAgentResponse(Guid agentId, string content, bool visibleToCustomer, int version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/responses",
            ctx => new RecordAgentResponseToIncident(ctx.CreatedId<Guid>(), agentId, content, visibleToCustomer, version));

    public static TestStep RecordCustomerResponse(Guid customerId, string content, int version) =>
        Post(ctx => $"/api/customers/{customerId}/incidents/{ctx.CreatedId<Guid>()}/responses",
            ctx => new RecordCustomerResponseToIncident(ctx.CreatedId<Guid>(), customerId, content, version));

    public static TestStep ResolveIncident(Guid agentId, ResolutionType resolution, int version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/resolve",
            ctx => new ResolveIncident(ctx.CreatedId<Guid>(), agentId, resolution, version));

    public static TestStep AcknowledgeIncident(Guid customerId, int version) =>
        Post(ctx => $"/api/customers/{customerId}/incidents/{ctx.CreatedId<Guid>()}/acknowledge",
            ctx => new AcknowledgeResolution(ctx.CreatedId<Guid>(), customerId, version));

    public static TestStep CloseIncident(Guid agentId, int version) =>
        Post(ctx => $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/close",
            ctx => new CloseIncident(ctx.CreatedId<Guid>(), version));

    public static TestStep InitiateBatchResolution(Guid agentId, List<Guid> incidentIds, ResolutionType resolution,
        Action<Guid>? created = null) =>
        Request(async (client, ctx) =>
        {
            var response = await client.PostAsJsonAsync($"/api/agents/{agentId}/incidents/resolve",
                new InitiateIncidentsBatchResolution(incidentIds, agentId, resolution), ctx.CancellationToken);
            if (response.IsSuccessStatusCode)
                created?.Invoke(response.GetCreatedId<Guid>());

            return response;
        });

    public static TestStep GetBatchResolution(Func<Guid> batchId) =>
        Get(_ => $"/api/incidents/resolution/{batchId()}");

    public static TestStep GetCreatedLocation() =>
        Get(ctx => ctx.Responses[^1].Headers.Location!.OriginalString);

}
