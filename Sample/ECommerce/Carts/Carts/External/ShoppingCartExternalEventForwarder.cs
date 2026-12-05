using Carts.Messaging;

namespace Carts.External;

public class ShoppingCartExternalEventForwarder(ShoppingCartSummaries summaries, MessageBus messageBus)
{
    public static bool CanHandle(ShoppingCartEvent @event) =>
        @event is ShoppingCartEvent.ShoppingCartCheckedOut;

    public Task Handle(ShoppingCartEvent @event, long version, CancellationToken ct) =>
        @event switch
        {
            ShoppingCartEvent.ShoppingCartCheckedOut checkedOut => OnCheckedOut(checkedOut, version, ct),
            _ => throw new ArgumentException($"Unexpected event {@event}")
        };

    private async Task OnCheckedOut(ShoppingCartEvent.ShoppingCartCheckedOut @event, long version,
        CancellationToken ct)
    {
        var cart = await Get(@event.ShoppingCartId, version, ct);

        var externalEvent = new ShoppingCartCheckedOut(
            @event.ShoppingCartId,
            cart.CustomerId,
            cart.ProductItems,
            cart.TotalPrice,
            @event.CheckedOutAt
        );

        await messageBus.Publish([externalEvent], ct);
    }

    private async Task<ShoppingCartSummary> Get(string shoppingCartId, long version, CancellationToken ct)
    {
        var summary = await summaries.Get(shoppingCartId, ct);

        return summary != null && summary.Version >= version
            ? summary
            : throw new InvalidOperationException(
                $"Summary of shopping cart '{shoppingCartId}' has not reached version {version} yet");
    }
}
