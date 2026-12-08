using Carts.Messaging;
using Core.Messaging;
using JasperFx.Events;

namespace Carts.External;

public class ShoppingCartExternalEventForwarder(IMessageBus messageBus)
{
    public async Task Handle(
        IEvent<ShoppingCartEvent.ShoppingCartCheckedOut> @event,
        IQueryEventStore events,
        CancellationToken ct
    )
    {
        var cart = (await events.AggregateStreamAsync<ShoppingCartSummary>(@event.StreamKey!, @event.Version, token: ct))!;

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
