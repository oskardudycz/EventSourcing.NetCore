using Confluent.Kafka;
using Core.Events;
using Core.OpenTelemetry.Serialization;
using Core.Reflection;
using Core.Serialization.SystemTextJson;

namespace Core.Kafka.Events;

public static class EventEnvelopeExtensions
{
    public static IEventEnvelope? ToEventEnvelope(this ConsumeResult<string, string> message)
    {
        var eventType = TypeProvider.GetTypeFromAnyReferencingAssembly(message.Message.Key);

        if (eventType == null)
        {
            return null;
        }

        var eventEnvelopeType = typeof(EventEnvelope<>).MakeGenericType(eventType);

        // deserialize event
        return message.Message.Value.FromJson(eventEnvelopeType, new PropagationContextJsonConverter()) as IEventEnvelope;
    }
}
