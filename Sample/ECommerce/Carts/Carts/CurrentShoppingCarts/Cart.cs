namespace Carts.CurrentShoppingCarts;

public record Cart(
    string ShoppingCartId,
    Guid CustomerId,
    IReadOnlyList<Cart.Line> Lines,
    double TotalPrice,
    bool CheckedOut,
    long Version
)
{
    public record Line(
        Guid ProductId,
        int Quantity,
        double UnitPrice
    );
}
