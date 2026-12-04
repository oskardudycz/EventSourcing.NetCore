using JasperFx.Core;

namespace Carts.CurrentCart;

public record CustomerShoppingCart(
    Guid CustomerId,
    string ShoppingCartId,
    ShoppingCartStatus Status,
    [property: JasperFxIgnore] long Version
);
