using Carts.Messaging;
using JasperFx.Events;

namespace Carts.External;

public class ShoppingCartExternalEventForwarder(MessageBus messageBus)
{
    public async Task Handle(
        IEvent<ShoppingCartEvent.ShoppingCartCheckedOut> @event,
        IQueryEventStore events,
        CancellationToken ct
    )
    {
        var cart = await events.AggregateStreamAsync<ShoppingCartSummary>(@event.StreamKey!, @event.Version, token: ct)
                   ?? throw new InvalidOperationException(
                       $"Shopping cart '{@event.Data.ShoppingCartId}' has no products to check out");

        var externalEvent = new ShoppingCartCheckedOut(
            @event.Data.ShoppingCartId,
            cart.CustomerId,
            cart.ProductItems,
            cart.TotalPrice,
            @event.Data.CheckedOutAt
        );

        await messageBus.Publish([externalEvent], ct);
    }
}
