using Marten;

namespace Carts.CurrentCart;

public class CustomerShoppingCarts(IDocumentStore store)
{
    public async Task<string?> CurrentOf(Guid customerId, CancellationToken ct)
    {
        await using var session = store.QuerySession();

        var current = await session.Query<CustomerShoppingCart>()
            .FirstOrDefaultAsync(
                cart => cart.CustomerId == customerId && !ShoppingCartStatusExtensions.Closed.Contains(cart.Status),
                ct
            );

        return current?.ShoppingCartId;
    }

    public async Task<int> CountOf(Guid customerId, CancellationToken ct)
    {
        await using var session = store.QuerySession();

        return await session.Query<CustomerShoppingCart>().CountAsync(cart => cart.CustomerId == customerId, ct);
    }
}
