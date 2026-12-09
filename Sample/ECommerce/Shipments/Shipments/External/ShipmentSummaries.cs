using Marten;
using Shipments.Messaging;

namespace Shipments.External;

public class ShipmentSummaries(IDocumentStore store)
{
    public async Task<ShipmentSummary?> Get(ShipmentId shipmentId, CancellationToken ct)
    {
        await using var session = store.QuerySession();

        return await session.LoadAsync<ShipmentSummary>(shipmentId.Value, ct);
    }
}
