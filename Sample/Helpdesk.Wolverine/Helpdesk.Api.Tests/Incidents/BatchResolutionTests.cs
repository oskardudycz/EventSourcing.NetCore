using System.Collections.Immutable;
using Helpdesk.Api.Incidents;
using Helpdesk.Api.Incidents.ResolutionBatch;
using Ogooreck.API;
using Xunit;
using static System.Net.HttpStatusCode;
using static Helpdesk.Api.Tests.Incidents.Fixtures.Scenarios;
using static Helpdesk.Api.Tests.Incidents.IncidentRequests;
using static Ogooreck.API.ApiSpecification;

namespace Helpdesk.Api.Tests.Incidents;

public class BatchResolutionTests(HelpdeskApi api)
{
    private readonly Guid customerId = Guid.CreateVersion7();
    private readonly Guid agentId = Guid.CreateVersion7();
    private readonly ResolutionType resolution = ResolutionType.Permanent;
    private readonly List<Guid> incidentIds = [];
    private Guid batchId;

    private TestStep[] ThreeLoggedIncidents =>
    [
        ..LoggedIncident(customerId, incidentIds.Add),
        ..LoggedIncident(customerId, incidentIds.Add),
        ..LoggedIncident(customerId, incidentIds.Add)
    ];

    private TestStep InitiatedBatchResolution =>
        InitiateBatchResolution(agentId, incidentIds, resolution, id => batchId = id);

    [Fact]
    public Task InitiatingABatchResolution_ReturnsItsLocation() =>
        api.Given(ThreeLoggedIncidents)
            .When(InitiatedBatchResolution)
            .Then([
                ExpectResponse(Created,
                    Location(location => location.StartsWith($"/api/incidents/resolution/{batchId}", StringComparison.Ordinal)))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task ReadingTheReturnedLocation_ShowsTheBatchResolutionAsInitiated() =>
        api.Given(ThreeLoggedIncidents, InitiatedBatchResolution)
            .When(GetCreatedLocation())
            .Then([
                ExpectResponse(OK,
                    Body(_ => new IncidentsBatchResolution(
                        batchId,
                        incidentIds.ToImmutableDictionary(id => id, _ => ResolutionStatus.Pending),
                        ResolutionStatus.Pending,
                        1
                    )))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task ReadingAnInitiatedBatchResolution_ShowsEveryIncidentResolved() =>
        api.Given(ThreeLoggedIncidents, InitiatedBatchResolution)
            .When(GetBatchResolution(() => batchId))
            .Then([
                ExpectResponse(OK,
                    Body(_ => new IncidentsBatchResolution(
                        batchId,
                        incidentIds.ToImmutableDictionary(id => id, _ => ResolutionStatus.Resolved),
                        ResolutionStatus.Resolved,
                        incidentIds.Count + 2
                    )))
            ], TestContext.Current.CancellationToken);
}
