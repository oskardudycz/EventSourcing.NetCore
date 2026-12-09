using Marten;
using Orders.Messaging;

namespace Orders.OrderStatuses;

public class OrderStatuses(IDocumentStore store)
{
    public async Task<OrderStatusDocument?> Get(OrderId orderId, CancellationToken ct)
    {
        await using var session = store.QuerySession();

        return await session.LoadAsync<OrderStatusDocument>(OrderFacade.MapToStreamId(orderId), ct);
    }
}
