using Marten;

namespace Orders.CustomerOrders;

public class CustomerOrders(IDocumentStore store)
{
    public async Task<IReadOnlyList<CustomerOrder>> Of(Guid customerId, CancellationToken ct)
    {
        await using var session = store.QuerySession();

        var orders = await session.Query<CustomerOrderDocument>()
            .Where(order => order.CustomerId == customerId)
            .OrderByDescending(order => order.PlacedAt)
            .ToListAsync(ct);

        return orders.Select(order => order.ToResponse()).ToList();
    }
}
