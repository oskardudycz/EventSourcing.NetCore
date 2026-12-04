namespace Carts.Messaging;

public abstract record ShoppingCartEvent
{
    public record ProductItemAddedToShoppingCart(
        string ShoppingCartId,
        Guid CustomerId,
        PricedProductItem ProductItem,
        DateTimeOffset AddedAt
    ): ShoppingCartEvent;

    public record ProductItemRemovedFromShoppingCart(
        string ShoppingCartId,
        PricedProductItem ProductItem,
        DateTimeOffset RemovedAt
    ): ShoppingCartEvent;

    public record ProductItemPriceChanged(
        string ShoppingCartId,
        Guid ProductId,
        double OldUnitPrice,
        double NewUnitPrice,
        DateTimeOffset ChangedAt
    ): ShoppingCartEvent;

    public record ShoppingCartCheckedOut(
        string ShoppingCartId,
        DateTimeOffset CheckedOutAt
    ): ShoppingCartEvent;

    private ShoppingCartEvent() { }
}
