namespace Carts.Messaging;

public abstract record ShoppingCartCommand
{
    public record AddProductItemToShoppingCart(
        string ShoppingCartId,
        Guid CustomerId,
        ProductItem ProductItem,
        double? CurrentUnitPrice,
        DateTimeOffset? Now
    ): ShoppingCartCommand;

    public record RemoveProductItemFromShoppingCart(
        string ShoppingCartId,
        ProductItem ProductItem,
        long ExpectedVersion,
        DateTimeOffset? Now
    ): ShoppingCartCommand;

    public record CheckOutShoppingCart(
        string ShoppingCartId,
        long ExpectedVersion,
        IReadOnlyDictionary<Guid, double>? CurrentUnitPrices,
        DateTimeOffset? Now
    ): ShoppingCartCommand;

    private ShoppingCartCommand() { }
}
