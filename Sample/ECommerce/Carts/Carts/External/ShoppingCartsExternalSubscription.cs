using Carts.Messaging;
using Core.Messaging;
using Core.OpenTelemetry;
using JasperFx.Events;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Marten;
using Marten.Subscriptions;
using Microsoft.Extensions.DependencyInjection;
using MessageMetadata = Core.Events.MessageMetadata;

namespace Carts.External;

public class ShoppingCartsExternalSubscription(IServiceProvider services): SubscriptionBase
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

            await MessageContext.Handle(
                $"handle {nameof(ShoppingCartEvent.ShoppingCartCheckedOut)}",
                MetadataOf(@event),
                () => forwarder.Handle(checkedOut, operations.Events, cancellationToken)
            );
        }

        return NullChangeListener.Instance;
    }

    private static MessageMetadata MetadataOf(IEvent @event) =>
        new(
            @event.Id.ToString(),
            @event.CorrelationId ?? @event.Id.ToString(),
            @event.CausationId ?? @event.CorrelationId ?? @event.Id.ToString(),
            @event.GetHeader(MessageContext.CustomerId)?.ToString(),
            TelemetryPropagator.Extract(@event.Headers, TraceContextOf)
        );

    private static IEnumerable<string> TraceContextOf(Dictionary<string, object>? headers, string key) =>
        headers != null && headers.TryGetValue(key, out var value) && value.ToString() is { } text ? [text] : [];
}
