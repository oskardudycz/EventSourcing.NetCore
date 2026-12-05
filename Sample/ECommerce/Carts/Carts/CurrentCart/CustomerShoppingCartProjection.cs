using Marten.Events.Aggregation;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.CurrentCart;

public class CustomerShoppingCartProjection: SingleStreamProjection<CustomerShoppingCart, string>
{
    public CustomerShoppingCart Create(ProductItemAddedToShoppingCart @event) =>
        new(@event.CustomerId, @event.ShoppingCartId, ShoppingCartStatus.Pending);

    public CustomerShoppingCart Apply(ShoppingCartCheckedOut @event, CustomerShoppingCart current) =>
        current with { Status = ShoppingCartStatus.CheckedOut };
}
