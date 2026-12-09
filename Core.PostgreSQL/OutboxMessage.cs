using System.Text;
using System.Text.Json;
using Core.Events;
using Core.Messaging;
using Core.OpenTelemetry;

namespace Core.PostgreSQL;

public record OutboxMessage(
    string StreamId,
    Guid MessageId,
    string MessageType,
    string Data,
    string Metadata
)
{
    public static OutboxMessage From(MessageSerializer serializer, object message, string? streamId)
    {
        var values = MessageContext.Inherit();
        var metadata = new Dictionary<string, string>
        {
            [MessageContext.CorrelationId] = values.CorrelationId,
            [MessageContext.CausationId] = values.CausationId
        };
        if (values.CustomerId != null)
            metadata[MessageContext.CustomerId] = values.CustomerId;
        values.PropagationContext?.Inject(metadata, (carrier, key, value) => carrier[key] = value);

        return new OutboxMessage(
            streamId ?? Guid.NewGuid().ToString(),
            Guid.NewGuid(),
            serializer.TypeNameOf(message.GetType()),
            Encoding.UTF8.GetString(serializer.Write(message)),
            JsonSerializer.Serialize(metadata)
        );
    }

    public object Read(MessageSerializer serializer) =>
        serializer.Read(MessageType, Encoding.UTF8.GetBytes(Data));

    public MessageMetadata ToMetadata(long? globalPosition = null)
    {
        var values = JsonSerializer.Deserialize<Dictionary<string, string>>(Metadata) ?? [];
        var messageId = MessageId.ToString();
        var correlationId = values.GetValueOrDefault(MessageContext.CorrelationId) ?? messageId;

        return new MessageMetadata(
            messageId,
            correlationId,
            values.GetValueOrDefault(MessageContext.CausationId) ?? correlationId,
            values.GetValueOrDefault(MessageContext.CustomerId),
            TelemetryPropagator.Extract(values, (carrier, key) =>
                carrier.TryGetValue(key, out var value) ? [value] : []),
            StreamId,
            LogPosition: (ulong?)globalPosition
        );
    }
}
