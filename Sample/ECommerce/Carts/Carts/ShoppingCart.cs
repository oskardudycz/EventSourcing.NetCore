using Carts.Products;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts;

public record ShoppingCart(string? ShoppingCartId, ProductItems ProductItems, ShoppingCartStatus? Status)
{
    public static ShoppingCart Initial() => new(null, ProductItems.Empty(), null);

    public bool IsCheckedOut => Status == ShoppingCartStatus.CheckedOut;

    internal bool IsClosed => Status == null || Status.Value.IsClosed();

    public static ShoppingCart Evolve(ShoppingCart state, Messaging.ShoppingCartEvent @event) =>
        @event switch
        {
            ProductItemAddedToShoppingCart added =>
                new ShoppingCart(
                    state.Status == null ? added.ShoppingCartId : state.ShoppingCartId,
                    state.ProductItems.Add(added.ProductItem),
                    state.Status ?? ShoppingCartStatus.Pending),
            ProductItemRemovedFromShoppingCart removed =>
                state with { ProductItems = state.ProductItems.Remove(removed.ProductItem) },
            ProductItemPriceChanged priceChanged =>
                state with
                {
                    ProductItems = state.ProductItems.ChangeUnitPrice(priceChanged.ProductId, priceChanged.NewUnitPrice)
                },
            ShoppingCartCheckedOut => state with { Status = ShoppingCartStatus.CheckedOut },
            _ => state
        };
}

public enum ShoppingCartStatus
{
    Pending,
    CheckedOut
}

public static class ShoppingCartStatusExtensions
{
    public static readonly ShoppingCartStatus[] Closed = [ShoppingCartStatus.CheckedOut];

    public static bool IsClosed(this ShoppingCartStatus status) => Closed.Contains(status);
}
