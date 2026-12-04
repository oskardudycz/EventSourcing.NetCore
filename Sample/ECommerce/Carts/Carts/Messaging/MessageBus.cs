using Core.Events;
using Core.Events.External;
using Core.OpenTelemetry;

namespace Carts.Messaging;

public class MessageBus(IExternalEventProducer producer)
{
    private static readonly Type[] Routed = [typeof(ShoppingCartCheckedOut)];

    public async Task Publish(IReadOnlyList<object> messages, CancellationToken ct)
    {
        var unrouted = messages.FirstOrDefault(message => !Routed.Contains(message.GetType()));

        if (unrouted != null)
            throw new InvalidOperationException($"No route for message of type {unrouted.GetType().FullName}");

        foreach (var message in messages)
            await producer.Publish(
                EventEnvelope.From(
                    message,
                    new EventMetadata(Guid.CreateVersion7().ToString(), 0, 0, TelemetryPropagator.GetPropagationContext())
                ),
                ct
            );
    }
}
