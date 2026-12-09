using Marten;
using Orders.Messaging;

namespace Orders.Pending;

public class PendingOrders(IDocumentStore store)
{
    public async Task<long> Count(CancellationToken ct)
    {
        await using var session = store.QuerySession();

        return await session.Query<PendingOrder>().CountAsync(ct);
    }

    public async Task<IReadOnlyList<OrderId>> All(CancellationToken ct)
    {
        await using var session = store.QuerySession();

        var pending = await session.Query<PendingOrder>().ToListAsync(ct);

        return pending.Select(order => new OrderId(order.OrderId)).ToList();
    }
}
