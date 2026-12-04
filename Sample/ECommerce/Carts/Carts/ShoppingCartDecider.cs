using Carts.Messaging;
using static Carts.Messaging.ShoppingCartCommand;
using static Carts.Messaging.ShoppingCartEvent;

namespace Carts;

public static class ShoppingCartDecider
{
    public static ShoppingCartEvent[] Decide(ShoppingCartCommand command, ShoppingCart state) =>
        command switch
        {
            AddProductItemToShoppingCart add => AddProductItem(add, state),
            RemoveProductItemFromShoppingCart remove => RemoveProductItem(remove, state),
            CheckOutShoppingCart checkOut => CheckOut(checkOut, state),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, null)
        };

    public static ShoppingCartEvent[] AddProductItem(AddProductItemToShoppingCart command, ShoppingCart state)
    {
        if (state.Status != null && state.Status.Value.IsClosed())
            throw new InvalidOperationException($"Adding product item for cart in '{state.Status}' status is not allowed.");

        var productItem = command.ProductItem;
        var unitPrice = state.ProductItems.Find(productItem.ProductId)?.UnitPrice ?? command.CurrentUnitPrice!.Value;

        return
        [
            new ProductItemAddedToShoppingCart(
                command.ShoppingCartId,
                command.CustomerId,
                new PricedProductItem(productItem, unitPrice),
                command.Now.GetValueOrDefault())
        ];
    }

    public static ShoppingCartEvent[] RemoveProductItem(RemoveProductItemFromShoppingCart command, ShoppingCart state)
    {
        if (state.IsClosed)
            throw new InvalidOperationException($"Removing product item for cart in '{state.Status}' status is not allowed.");

        var current = state.ProductItems.Find(command.ProductItem.ProductId)
                      ?? throw new InvalidOperationException("Product item wasn't found");
        var pricedProductItem = new PricedProductItem(command.ProductItem, current.UnitPrice);

        state.ProductItems.AssertThatCanRemove(pricedProductItem);

        return [new ProductItemRemovedFromShoppingCart(state.ShoppingCartId!, pricedProductItem, command.Now.GetValueOrDefault())];
    }

    public static ShoppingCartEvent[] CheckOut(CheckOutShoppingCart command, ShoppingCart state)
    {
        if (state.IsCheckedOut)
            return [];

        if (state.IsClosed)
            throw new InvalidOperationException($"Checking out cart in '{state.Status}' status is not allowed.");

        if (state.ProductItems.Items.Count == 0)
            throw new InvalidOperationException("Checking out an empty cart is not allowed.");

        var priceChanges = state.ProductItems.Items
            .Select(current => new ProductItemPriceChanged(
                state.ShoppingCartId!,
                current.ProductId,
                current.UnitPrice,
                command.CurrentUnitPrices![current.ProductId],
                command.Now.GetValueOrDefault()))
            .Where(change => change.NewUnitPrice != change.OldUnitPrice)
            .ToArray<ShoppingCartEvent>();

        if (priceChanges.Length > 0)
            return priceChanges;

        return [new ShoppingCartEvent.ShoppingCartCheckedOut(state.ShoppingCartId!, command.Now.GetValueOrDefault())];
    }
}
