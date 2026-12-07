using System.Text.Json;
using Core.Events;
using Core.Messaging;
using Core.OpenTelemetry;
using KurrentDB.Client;

namespace Core.KurrentDB.Serialization;

public class KurrentDBSerializer(MessageSerializer serializer)
{
    private const string CorrelationId = "$correlationId";
    private const string CausationId = "$causationId";

    public string TypeNameOf(Type eventType) => serializer.TypeNameOf(eventType);

    public T? Deserialize<T>(ResolvedEvent resolvedEvent) where T : class =>
        Deserialize(resolvedEvent) as T;

    public object? Deserialize(ResolvedEvent resolvedEvent) =>
        serializer.IsKnown(resolvedEvent.Event.EventType)
            ? serializer.Read(resolvedEvent.Event.EventType, resolvedEvent.Event.Data.ToArray())
            : null;

    public IMessageEnvelope? ToMessageEnvelope(ResolvedEvent resolvedEvent)
    {
        var @event = Deserialize(resolvedEvent);

        if (@event == null)
            return null;

        var recorded = resolvedEvent.Event;
        var metadata = MetadataOf(resolvedEvent);
        var messageId = recorded.EventId.ToString();
        var correlationId = metadata.GetValueOrDefault(CorrelationId) ?? messageId;

        return MessageEnvelope.From(@event, new MessageMetadata(
            messageId,
            correlationId,
            metadata.GetValueOrDefault(CausationId) ?? correlationId,
            metadata.GetValueOrDefault(MessageContext.CustomerId),
            TelemetryPropagator.Extract(metadata, static (values, key) =>
                values.TryGetValue(key, out var value) && value != null ? [value] : []),
            new MessageSource.InStream(
                recorded.EventStreamId,
                recorded.EventNumber.ToUInt64(),
                recorded.Position.CommitPosition,
                recorded.Created
            )
        ));
    }

    public EventData ToEventData(object @event)
    {
        var values = MessageContext.Inherit();
        var metadata = new Dictionary<string, string>
        {
            [CorrelationId] = values.CorrelationId,
            [CausationId] = values.CausationId
        };
        if (values.CustomerId != null)
            metadata[MessageContext.CustomerId] = values.CustomerId;
        values.PropagationContext?.Inject(metadata, static (headers, key, value) => headers[key] = value);

        return new EventData(
            Uuid.NewUuid(),
            serializer.TypeNameOf(@event.GetType()),
            serializer.Write(@event),
            JsonSerializer.SerializeToUtf8Bytes(metadata)
        );
    }

    private static Dictionary<string, string?> MetadataOf(ResolvedEvent resolvedEvent)
    {
        if (resolvedEvent.Event.Metadata.Length == 0)
            return [];

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string?>>(resolvedEvent.Event.Metadata.Span) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
