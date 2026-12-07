using Core.Events;
using Core.KurrentDB.Events;
using Core.KurrentDB.Serialization;
using KurrentDB.Client;
using MarketBasketAnalytics.Carts;
using Microsoft.Extensions.DependencyInjection;

namespace MarketBasketAnalytics.MarketBasketAnalysis;

public static class Configuration
{
    public static IServiceCollection AddMarketBasketAnalysis(this IServiceCollection services) =>
        services
            .AddEventHandler<ShoppingCartConfirmed>(async (sp, shoppingCartConfirmed, ct) =>
            {
                var eventStore = sp.GetRequiredService<KurrentDBClient>();
                var serializer = sp.GetRequiredService<KurrentDBSerializer>();

                var events = await CartProductItemsMatching.Handle(
                    (evolve, streamName, t) => eventStore.Find(serializer, evolve, streamName, t),
                    shoppingCartConfirmed,
                    ct
                );

                await eventStore.AppendToStreamAsync(
                    CartProductItemsMatching.ToStreamId(shoppingCartConfirmed.ShoppingCartId),
                    StreamState.NoStream,
                    events.Select(@event => serializer.ToEventData(@event)),
                    cancellationToken: ct
                );
            })
            .AddEventHandler<CartProductItemsMatched>(async (sp, cartProductItemsMatched, ct) =>
            {
                var eventStore = sp.GetRequiredService<KurrentDBClient>();
                var serializer = sp.GetRequiredService<KurrentDBSerializer>();

                var @event = await ProductRelationships.Handle(
                    (id, token) => eventStore.ReadLastEvent<ProductRelationshipsCalculated>(serializer, id, token),
                    cartProductItemsMatched,
                    ct
                );

                await eventStore.AppendToStreamWithSingleEvent(
                    serializer,
                    ProductRelationships.ToStreamId(cartProductItemsMatched.ProductId),
                    @event,
                    ct
                );
            });
}
