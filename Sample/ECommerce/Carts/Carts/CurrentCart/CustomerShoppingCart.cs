namespace Carts.CurrentCart;

public record CustomerShoppingCart(
    Guid CustomerId,
    string ShoppingCartId,
    ShoppingCartStatus Status
);
