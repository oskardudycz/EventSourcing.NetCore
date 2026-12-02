namespace Carts.Messaging;

public record ProductItem(
    Guid ProductId,
    int Quantity
);

public record PricedProductItem(
    ProductItem ProductItem,
    double UnitPrice
);

public record ShoppingCartCheckedOut(
    string CartId,
    Guid CustomerId,
    PricedProductItem[] ProductItems,
    double TotalPrice,
    DateTimeOffset CheckedOutAt
);
