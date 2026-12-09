using Marten;
using Orders.Messaging;

namespace Orders.Unpaid;

public class OrdersAwaitingPayment(IDocumentStore store)
{
    public async Task<long> Count(CancellationToken ct)
    {
        await using var session = store.QuerySession();

        return await session.Query<OrderAwaitingPayment>().CountAsync(ct);
    }

    public async Task<IReadOnlyList<OrderId>> OverdueAt(DateTimeOffset now, CancellationToken ct)
    {
        await using var session = store.QuerySession();

        var overdue = await session.Query<OrderAwaitingPayment>()
            .Where(order => order.DueAt <= now)
            .ToListAsync(ct);

        return overdue.Select(order => new OrderId(order.OrderId)).ToList();
    }
}
