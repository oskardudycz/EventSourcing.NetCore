namespace Carts.CurrentShoppingCarts;

public record AddProductItemRequest(
    Guid ProductId,
    int Quantity
);
