using Core.Events;

namespace ECommerce.ShoppingCarts.GettingCarts;

public record ShoppingCartShortInfo
{
    public Guid Id { get; set; }
    public Guid ClientId { get; set; }
    public int TotalItemsCount { get; set; }
    public decimal TotalPrice { get; set; }
    public ShoppingCartStatus Status { get; set; }
    public int Version { get; set; }

    public ulong LastProcessedPosition { get; set; }
}

public static class ShoppingCartShortInfoProjection
{
    public static ShoppingCartShortInfo Handle(MessageEnvelope<ShoppingCartOpened> eventEnvelope)
    {
        var (shoppingCartId, clientId) = eventEnvelope.Message;

        return new ShoppingCartShortInfo
        {
            Id = shoppingCartId,
            ClientId = clientId,
            TotalItemsCount = 0,
            Status = ShoppingCartStatus.Pending,
            Version = 0,
            LastProcessedPosition = eventEnvelope.Metadata.Stream().LogPosition
        };
    }

    public static void Handle(ShoppingCartShortInfo view, MessageEnvelope<ProductItemAddedToShoppingCart> eventEnvelope)
    {
        if (view.LastProcessedPosition >= eventEnvelope.Metadata.Stream().LogPosition)
            return;

        var productItem = eventEnvelope.Message.ProductItem;

        view.TotalItemsCount += productItem.Quantity;
        view.TotalPrice += productItem.TotalPrice;
        view.Version++;
        view.LastProcessedPosition = eventEnvelope.Metadata.Stream().LogPosition;
    }

    public static void Handle(ShoppingCartShortInfo view, MessageEnvelope<ProductItemRemovedFromShoppingCart> eventEnvelope)
    {
        if (view.LastProcessedPosition >= eventEnvelope.Metadata.Stream().LogPosition)
            return;

        var productItem = eventEnvelope.Message.ProductItem;

        view.TotalItemsCount -= productItem.Quantity;
        view.TotalPrice -= productItem.TotalPrice;
        view.Version++;
        view.LastProcessedPosition = eventEnvelope.Metadata.Stream().LogPosition;
    }

    public static void Handle(ShoppingCartShortInfo view, MessageEnvelope<ShoppingCartConfirmed> eventEnvelope)
    {
        if (view.LastProcessedPosition >= eventEnvelope.Metadata.Stream().LogPosition)
            return;

        view.Status = ShoppingCartStatus.Confirmed;
        view.Version++;
        view.LastProcessedPosition = eventEnvelope.Metadata.Stream().LogPosition;
    }

    public static void Handle(ShoppingCartShortInfo view, MessageEnvelope<ShoppingCartCanceled> eventEnvelope)
    {
        if (view.LastProcessedPosition >= eventEnvelope.Metadata.Stream().LogPosition)
            return;

        view.Status = ShoppingCartStatus.Canceled;
        view.Version++;
        view.LastProcessedPosition = eventEnvelope.Metadata.Stream().LogPosition;
    }
}
