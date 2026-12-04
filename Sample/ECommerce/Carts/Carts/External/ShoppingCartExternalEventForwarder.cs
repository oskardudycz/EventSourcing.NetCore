using Carts.Messaging;

namespace Carts.External;

public class ShoppingCartExternalEventForwarder(ShoppingCartSummaries summaries, MessageBus messageBus)
{
    public static bool CanHandle(ShoppingCartEvent @event) =>
        @event is ShoppingCartEvent.ShoppingCartCheckedOut;

    public Task Handle(ShoppingCartEvent @event, long streamPosition, CancellationToken ct) =>
        @event switch
        {
            ShoppingCartEvent.ShoppingCartCheckedOut checkedOut => OnCheckedOut(checkedOut, streamPosition, ct),
            _ => throw new ArgumentException($"Unexpected event {@event}")
        };

    private async Task OnCheckedOut(ShoppingCartEvent.ShoppingCartCheckedOut @event, long streamPosition,
        CancellationToken ct)
    {
        var cart = await Get(@event.ShoppingCartId, streamPosition, ct);

        var externalEvent = new ShoppingCartCheckedOut(
            @event.ShoppingCartId,
            cart.CustomerId,
            cart.ProductItems,
            cart.TotalPrice,
            @event.CheckedOutAt
        );

        await messageBus.Publish([externalEvent], ct);
    }

    private async Task<ShoppingCartSummary> Get(string shoppingCartId, long streamPosition, CancellationToken ct)
    {
        var summary = await summaries.Get(shoppingCartId, ct);

        return summary != null && summary.Version >= streamPosition
            ? summary
            : throw new InvalidOperationException(
                $"Summary of shopping cart '{shoppingCartId}' has not reached position {streamPosition} yet");
    }
}
