using Carts.CurrentShoppingCarts;
using Carts.Messaging;
using Carts.Products;
using JasperFx.Events;
using Marten.Events.Aggregation;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.GettingCart;

public class CartProjection: SingleStreamProjection<Cart, string>
{
    public Cart Create(IEvent<ProductItemAddedToShoppingCart> @event) =>
        CartWith(
            @event.Data.ShoppingCartId,
            @event.Data.CustomerId,
            ProductItems.Empty().Add(@event.Data.ProductItem),
            false,
            @event
        );

    public Cart Apply(IEvent<ProductItemAddedToShoppingCart> @event, Cart current) =>
        CartWith(current, ProductItemsOf(current).Add(@event.Data.ProductItem), @event);

    public Cart Apply(IEvent<ProductItemRemovedFromShoppingCart> @event, Cart current) =>
        CartWith(current, ProductItemsOf(current).Remove(@event.Data.ProductItem), @event);

    public Cart Apply(IEvent<ProductItemPriceChanged> @event, Cart current) =>
        CartWith(current, ProductItemsOf(current).ChangeUnitPrice(@event.Data.ProductId, @event.Data.NewUnitPrice), @event);

    public Cart Apply(IEvent<ShoppingCartEvent.ShoppingCartCheckedOut> @event, Cart current) =>
        CartWith(current.ShoppingCartId, current.CustomerId, ProductItemsOf(current), true, @event);

    private static Cart CartWith(Cart current, ProductItems productItems, IEvent @event) =>
        CartWith(current.ShoppingCartId, current.CustomerId, productItems, current.CheckedOut, @event);

    private static Cart CartWith(
        string shoppingCartId,
        Guid customerId,
        ProductItems productItems,
        bool checkedOut,
        IEvent @event
    ) =>
        new(
            shoppingCartId,
            customerId,
            productItems.Items.Select(item => new Cart.Line(item.ProductId, item.Quantity, item.UnitPrice)).ToList(),
            productItems.TotalPrice(),
            checkedOut,
            @event.Version
        );

    private static ProductItems ProductItemsOf(Cart cart) =>
        new(cart.Lines
            .Select(line => new PricedProductItem(new ProductItem(line.ProductId, line.Quantity), line.UnitPrice))
            .ToList());
}
