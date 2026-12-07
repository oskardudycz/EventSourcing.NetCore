using Core.Events;
using Core.KurrentDB.Serialization;
using KurrentDB.Client;

namespace Core.KurrentDB.Events;

public static class MessageEnvelopeExtensions
{
    public static IMessageEnvelope? ToMessageEnvelope(this ResolvedEvent resolvedEvent)
    {
        var eventData = resolvedEvent.Deserialize();
        var eventMetadata = resolvedEvent.DeserializePropagationContext();

        if (eventData == null)
            return null;

        var metaData = new MessageMetadata(
            resolvedEvent.Event.EventId.ToString(),
            resolvedEvent.Event.EventNumber.ToUInt64(),
            resolvedEvent.Event.Position.CommitPosition,
            eventMetadata
        );

        return MessageEnvelope.From(eventData, metaData);
    }
}
