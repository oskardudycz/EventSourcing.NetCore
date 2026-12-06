using Carts.CurrentShoppingCarts;
using Carts.Messaging;
using Carts.Products;
using Marten.Events.Aggregation;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts.GettingCart;

public class CartProjection: SingleStreamProjection<Cart, string>
{
    public Cart Create(ProductItemAddedToShoppingCart added) =>
        CartWith(
            added.ShoppingCartId,
            added.CustomerId,
            ProductItems.Empty().Add(added.ProductItem),
            false
        );

    public Cart Apply(ProductItemAddedToShoppingCart added, Cart current) =>
        CartWith(current, ProductItemsOf(current).Add(added.ProductItem));

    public Cart Apply(ProductItemRemovedFromShoppingCart removed, Cart current) =>
        CartWith(current, ProductItemsOf(current).Remove(removed.ProductItem));

    public Cart Apply(ProductItemPriceChanged priceChanged, Cart current) =>
        CartWith(current, ProductItemsOf(current).ChangeUnitPrice(priceChanged.ProductId, priceChanged.NewUnitPrice));

    public Cart Apply(ShoppingCartEvent.ShoppingCartCheckedOut checkedOut, Cart current) =>
        CartWith(current.ShoppingCartId, current.CustomerId, ProductItemsOf(current), true);

    private static Cart CartWith(Cart current, ProductItems productItems) =>
        CartWith(current.ShoppingCartId, current.CustomerId, productItems, current.CheckedOut);

    private static Cart CartWith(
        string shoppingCartId,
        Guid customerId,
        ProductItems productItems,
        bool checkedOut
    ) =>
        new(
            shoppingCartId,
            customerId,
            productItems.Items.Select(item => new Cart.Line(item.ProductId, item.Quantity, item.UnitPrice)).ToList(),
            productItems.TotalPrice(),
            checkedOut
        );

    private static ProductItems ProductItemsOf(Cart cart) =>
        new(cart.Lines
            .Select(line => new PricedProductItem(new ProductItem(line.ProductId, line.Quantity), line.UnitPrice))
            .ToList());
}
