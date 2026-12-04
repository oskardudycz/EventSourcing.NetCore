using Carts.Messaging;

namespace Carts.External;

public record ShoppingCartSummary(
    string ShoppingCartId,
    Guid CustomerId,
    PricedProductItem[] ProductItems,
    double TotalPrice,
    long Version
);
