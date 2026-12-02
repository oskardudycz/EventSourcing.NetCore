namespace Carts.Messaging;

public static class ShoppingCartCommand
{
    public record AddProductItemToShoppingCart(
        string ShoppingCartId,
        Guid CustomerId,
        ProductItem ProductItem,
        double? CurrentUnitPrice,
        DateTimeOffset? Now
    );
}
