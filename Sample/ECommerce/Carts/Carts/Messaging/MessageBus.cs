using Core.Events;
using Core.Kafka.Producers;
using Core.OpenTelemetry;

namespace Carts.Messaging;

public class MessageBus(KafkaProducer producer)
{
    public const string External = "shopping_carts-external";

    private static readonly Dictionary<Type, Func<object, string>> Keys = new()
    {
        [typeof(ShoppingCartCheckedOut)] = message => RoutingKeyOf(((ShoppingCartCheckedOut)message).CartId)
    };

    public async Task Publish(IReadOnlyList<object> messages, CancellationToken ct)
    {
        var unrouted = messages.FirstOrDefault(message => !Keys.ContainsKey(message.GetType()));

        if (unrouted != null)
            throw new InvalidOperationException($"No route for message of type {unrouted.GetType().FullName}");

        foreach (var message in messages)
            await producer.Publish(
                MessageEnvelope.From(
                    message,
                    new MessageMetadata(Guid.CreateVersion7().ToString(), 0, 0, TelemetryPropagator.GetPropagationContext())
                ),
                External,
                Keys[message.GetType()](message),
                ct
            );
    }

    private static string RoutingKeyOf(string urn) =>
        string.Join('.', urn.Split(':', 4)[1..]);
}
