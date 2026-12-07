using System.Text;
using Confluent.Kafka;
using Core.Events;
using Core.Kafka.Producers;
using Core.OpenTelemetry.Serialization;
using Core.Reflection;
using Core.Serialization.SystemTextJson;

namespace Core.Kafka.Events;

public static class MessageEnvelopeExtensions
{
    public static IMessageEnvelope? ToMessageEnvelope(this ConsumeResult<string, string> message)
    {
        var typeName = message.TypeName();

        if (typeName == null)
            return null;

        var eventType = TypeProvider.GetTypeFromAnyReferencingAssembly(typeName);

        if (eventType == null)
            return null;

        var eventEnvelopeType = typeof(MessageEnvelope<>).MakeGenericType(eventType);

        // deserialize event
        return message.Message.Value.FromJson(eventEnvelopeType, new PropagationContextJsonConverter(),
            new NoMessageSourceJsonConverter()) as IMessageEnvelope;
    }

    public static string? TypeName(this ConsumeResult<string, string> message) =>
        message.Message.Headers?.TryGetLastBytes(KafkaProducer.TypeId, out var typeName) == true
            ? Encoding.UTF8.GetString(typeName)
            : null;
}
