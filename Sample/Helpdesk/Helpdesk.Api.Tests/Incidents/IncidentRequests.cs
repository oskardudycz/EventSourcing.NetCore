using System.Net.Http.Headers;
using System.Net.Http.Json;
using Helpdesk.Api.Incidents;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public static class IncidentRequests
{
    public static TestStep LogIncident(Guid customerId, Contact contact, string description) =>
        Request((client, ctx) => client.PostAsJsonAsync(
            $"/api/customers/{customerId}/incidents/",
            new LogIncidentRequest(contact, description),
            ctx.CancellationToken
        ));

    public static TestStep GetIncident() =>
        Request((client, ctx) => client.GetAsync(
            $"/api/incidents/{ctx.CreatedId<Guid>()}",
            ctx.CancellationToken
        ));

    public static TestStep AssignAgent(Guid agentId, long version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/assign");
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep CategoriseIncident(Guid agentId, IncidentCategory category, long version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/category")
            {
                Content = JsonContent.Create(new CategoriseIncidentRequest(category))
            };
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep PrioritiseIncident(Guid agentId, IncidentPriority priority, long version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/priority")
            {
                Content = JsonContent.Create(new PrioritiseIncidentRequest(priority))
            };
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep RecordAgentResponse(Guid agentId, string content, bool visibleToCustomer, long version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/responses")
            {
                Content = JsonContent.Create(new RecordAgentResponseToIncidentRequest(content, visibleToCustomer))
            };
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep RecordCustomerResponse(Guid customerId, string content, long version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/customers/{customerId}/incidents/{ctx.CreatedId<Guid>()}/responses")
            {
                Content = JsonContent.Create(new RecordCustomerResponseToIncidentRequest(content))
            };
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep ResolveIncident(Guid agentId, ResolutionType resolution, long version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/resolve")
            {
                Content = JsonContent.Create(new ResolveIncidentRequest(resolution))
            };
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep AcknowledgeIncident(Guid customerId, long version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/customers/{customerId}/incidents/{ctx.CreatedId<Guid>()}/acknowledge");
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });

    public static TestStep CloseIncident(Guid agentId, long version) =>
        Request((client, ctx) =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post,
                $"/api/agents/{agentId}/incidents/{ctx.CreatedId<Guid>()}/close");
            request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(WeakETag(version)));
            return client.SendAsync(request, ctx.CancellationToken);
        });
}
