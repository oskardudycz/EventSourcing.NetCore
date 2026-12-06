using Core.Projections;

namespace Carts.CurrentShoppingCarts;

public record Cart(
    string ShoppingCartId,
    Guid CustomerId,
    IReadOnlyList<Cart.Line> Lines,
    double TotalPrice,
    bool CheckedOut,
    long Version = 0
): IVersioned
{
    public record Line(
        Guid ProductId,
        int Quantity,
        double UnitPrice
    );
}
