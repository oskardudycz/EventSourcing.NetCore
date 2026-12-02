namespace Carts.Messaging;

public static class ShoppingCartEvent
{
    public record ProductItemRemovedFromShoppingCart(
        string ShoppingCartId,
        PricedProductItem ProductItem,
        DateTimeOffset RemovedAt
    );
}
