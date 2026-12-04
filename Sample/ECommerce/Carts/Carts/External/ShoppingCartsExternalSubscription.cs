using System.Diagnostics;
using Carts.Messaging;
using Core.OpenTelemetry;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Marten;
using Marten.Subscriptions;
using Microsoft.Extensions.DependencyInjection;

namespace Carts.External;

public class ShoppingCartsExternalSubscription(
    IServiceProvider services,
    IActivityScope activityScope
): SubscriptionBase
{
    public override async Task<IChangeListener> ProcessEventsAsync(
        EventRange page,
        ISubscriptionController controller,
        IDocumentOperations operations,
        CancellationToken cancellationToken
    )
    {
        var summaries = services.GetRequiredService<ShoppingCartSummaries>();
        var forwarder = services.GetRequiredService<ShoppingCartExternalEventForwarder>();

        foreach (var @event in page.Events)
        {
            if (@event.Data is not ShoppingCartEvent shoppingCartEvent)
                continue;

            var streamPosition = @event.Version - 1;
            var parentContext = TelemetryPropagator.Extract(@event.Headers, TraceContextOf);

            await activityScope.Run($"{nameof(ShoppingCartsExternalSubscription)}/{shoppingCartEvent.GetType().Name}",
                async (_, ct) =>
                {
                    await summaries.Handle(shoppingCartEvent, streamPosition, ct);

                    if (ShoppingCartExternalEventForwarder.CanHandle(shoppingCartEvent))
                        await forwarder.Handle(shoppingCartEvent, streamPosition, ct);
                },
                new StartActivityOptions { Parent = parentContext.ActivityContext, Kind = ActivityKind.Consumer },
                cancellationToken
            );
        }

        return NullChangeListener.Instance;
    }

    private static IEnumerable<string> TraceContextOf(Dictionary<string, object>? headers, string key) =>
        headers != null && headers.TryGetValue(key, out var value) && value.ToString() is { } text ? [text] : [];
}
