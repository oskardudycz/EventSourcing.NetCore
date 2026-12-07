using Core.Events;

namespace ECommerce.ShoppingCarts.GettingCartById;

public class ShoppingCartDetails
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public ShoppingCartStatus Status { get; set; }
    public List<ShoppingCartDetailsProductItem> ProductItems { get; set; } = [];
    public int Version { get; set; }
    public ulong LastProcessedPosition { get; set; }
}

public class ShoppingCartDetailsProductItem
{
    public Guid ProductId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

public static class ShoppingCartDetailsProjection
{
    public static ShoppingCartDetails Handle(MessageEnvelope<ShoppingCartOpened> eventEnvelope)
    {
        var (shoppingCartId, clientId) = eventEnvelope.Message;

        return new ShoppingCartDetails
        {
            Id = shoppingCartId,
            ClientId = clientId,
            Status = ShoppingCartStatus.Pending,
            Version = 0,
            LastProcessedPosition = eventEnvelope.Metadata.Stream().LogPosition
        };
    }

    public static void Handle(ShoppingCartDetails view, MessageEnvelope<ProductItemAddedToShoppingCart> eventEnvelope)
    {
        if (view.LastProcessedPosition >= eventEnvelope.Metadata.Stream().LogPosition)
            return;

        var productItem = eventEnvelope.Message.ProductItem;
        var existingProductItem = view.ProductItems
            .FirstOrDefault(x => x.ProductId == productItem.ProductId);

        if (existingProductItem == null)
        {
            view.ProductItems.Add(new ShoppingCartDetailsProductItem
            {
                ProductId = productItem.ProductId,
                Quantity = productItem.Quantity,
                UnitPrice = productItem.UnitPrice
            });
        }
        else
        {
            existingProductItem.Quantity += productItem.Quantity;
        }

        view.Version++;
        view.LastProcessedPosition = eventEnvelope.Metadata.Stream().LogPosition;
    }

    public static void Handle(ShoppingCartDetails view, MessageEnvelope<ProductItemRemovedFromShoppingCart> eventEnvelope)
    {
        if (view.LastProcessedPosition >= eventEnvelope.Metadata.Stream().LogPosition)
            return;

        var productItem = eventEnvelope.Message.ProductItem;
        var existingProductItem = view.ProductItems
            .Single(x => x.ProductId == productItem.ProductId);

        if (existingProductItem.Quantity == productItem.Quantity)
            view.ProductItems.Remove(existingProductItem);
        else
            existingProductItem.Quantity -= productItem.Quantity;

        view.Version++;
        view.LastProcessedPosition = eventEnvelope.Metadata.Stream().LogPosition;
    }

    public static void Handle(ShoppingCartDetails view, MessageEnvelope<ShoppingCartConfirmed> eventEnvelope)
    {
        if (view.LastProcessedPosition >= eventEnvelope.Metadata.Stream().LogPosition)
            return;

        view.Status = ShoppingCartStatus.Confirmed;
        view.Version++;
        view.LastProcessedPosition = eventEnvelope.Metadata.Stream().LogPosition;
    }

    public static void Handle(ShoppingCartDetails view, MessageEnvelope<ShoppingCartCanceled> eventEnvelope)
    {
        if (view.LastProcessedPosition >= eventEnvelope.Metadata.Stream().LogPosition)
            return;

        view.Status = ShoppingCartStatus.Canceled;
        view.Version++;
        view.LastProcessedPosition = eventEnvelope.Metadata.Stream().LogPosition;
    }
}
