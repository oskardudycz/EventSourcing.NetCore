using JasperFx.Events;
using Marten.Events.Projections;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.CurrentCart;

public class CustomerShoppingCartProjection: MultiStreamProjection<CustomerShoppingCart, string>
{
    public CustomerShoppingCartProjection()
    {
        Identity<ProductItemAddedToShoppingCart>(e => e.ShoppingCartId);
        Identity<ShoppingCartCheckedOut>(e => e.ShoppingCartId);
    }

    public CustomerShoppingCart Create(IEvent<ProductItemAddedToShoppingCart> @event) =>
        new(@event.Data.CustomerId, @event.Data.ShoppingCartId, ShoppingCartStatus.Pending, @event.Version - 1);

    public CustomerShoppingCart Apply(IEvent<ProductItemAddedToShoppingCart> @event, CustomerShoppingCart current) =>
        current with { Version = @event.Version - 1 };

    public CustomerShoppingCart Apply(IEvent<ShoppingCartCheckedOut> @event, CustomerShoppingCart current) =>
        current with { Status = ShoppingCartStatus.CheckedOut, Version = @event.Version - 1 };
}
