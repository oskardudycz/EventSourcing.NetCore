using System.Diagnostics;
using Carts.Messaging;
using Core.OpenTelemetry;
using JasperFx.Events;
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
        var forwarder = services.GetRequiredService<ShoppingCartExternalEventForwarder>();

        foreach (var @event in page.Events)
        {
            if (@event is not IEvent<ShoppingCartEvent.ShoppingCartCheckedOut> checkedOut)
                continue;

            var parentContext = TelemetryPropagator.Extract(@event.Headers, TraceContextOf);

            await activityScope.Run($"{nameof(ShoppingCartsExternalSubscription)}/{nameof(ShoppingCartEvent.ShoppingCartCheckedOut)}",
                (_, ct) => forwarder.Handle(checkedOut, operations.Events, ct),
                new StartActivityOptions { Parent = parentContext.ActivityContext, Kind = ActivityKind.Consumer },
                cancellationToken
            );
        }

        return NullChangeListener.Instance;
    }

    private static IEnumerable<string> TraceContextOf(Dictionary<string, object>? headers, string key) =>
        headers != null && headers.TryGetValue(key, out var value) && value.ToString() is { } text ? [text] : [];
}
