using Core.Messaging;

namespace Core.Kafka.Messaging;

public class KafkaVersionedMessageConverter(MessageSerializer serializer)
{
    public object Read(string? typeName, byte[] body) =>
        typeName == null
            ? throw new UnreadableMessageException(UnreadableMessageException.UnknownType, "the record has no type header")
            : serializer.Read(typeName, body);
}
