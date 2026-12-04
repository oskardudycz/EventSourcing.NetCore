using Carts.Messaging;
using Carts.Products;
using Marten;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.External;

public class ShoppingCartSummaries(IDocumentStore store)
{
    public async Task Handle(ShoppingCartEvent @event, long streamPosition, CancellationToken ct)
    {
        await using var session = store.LightweightSession();

        var id = DocumentIdOf(@event);
        var current = await session.LoadAsync<ShoppingCartSummary>(id, ct);

        if (current != null && current.Version >= streamPosition)
            return;

        var document = Evolve(current, @event);

        if (document == null)
        {
            if (current != null)
                session.Delete(current);
        }
        else
            session.Store(document with { Version = streamPosition });

        await session.SaveChangesAsync(ct);
    }

    public async Task<ShoppingCartSummary?> Get(string shoppingCartId, CancellationToken ct)
    {
        await using var session = store.QuerySession();

        return await session.LoadAsync<ShoppingCartSummary>(shoppingCartId, ct);
    }

    private static string DocumentIdOf(ShoppingCartEvent @event) =>
        @event switch
        {
            ProductItemAddedToShoppingCart e => e.ShoppingCartId,
            ProductItemRemovedFromShoppingCart e => e.ShoppingCartId,
            ProductItemPriceChanged e => e.ShoppingCartId,
            ShoppingCartEvent.ShoppingCartCheckedOut e => e.ShoppingCartId,
            _ => throw new ArgumentException($"Unexpected event {@event}")
        };

    private static ShoppingCartSummary? Evolve(ShoppingCartSummary? current, ShoppingCartEvent @event) =>
        @event switch
        {
            ProductItemAddedToShoppingCart e => current == null
                ? WithProductItems(e.ShoppingCartId, e.CustomerId, ProductItems.Empty().Add(e.ProductItem))
                : WithProductItems(current.ShoppingCartId, current.CustomerId, ProductItemsOf(current).Add(e.ProductItem)),
            ProductItemRemovedFromShoppingCart e =>
                WithProductItems(current!.ShoppingCartId, current.CustomerId, ProductItemsOf(current).Remove(e.ProductItem)),
            ProductItemPriceChanged e =>
                WithProductItems(
                    current!.ShoppingCartId,
                    current.CustomerId,
                    ProductItemsOf(current).ChangeUnitPrice(e.ProductId, e.NewUnitPrice)
                ),
            _ => current
        };

    private static ShoppingCartSummary WithProductItems(string shoppingCartId, Guid customerId,
        ProductItems productItems) =>
        new(shoppingCartId, customerId, productItems.Items.ToArray(), productItems.TotalPrice(), 0);

    private static ProductItems ProductItemsOf(ShoppingCartSummary summary) =>
        new(summary.ProductItems.ToList());
}
