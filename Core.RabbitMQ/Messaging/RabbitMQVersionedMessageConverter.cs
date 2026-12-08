using Core.Messaging;

namespace Core.RabbitMQ.Messaging;

public class RabbitMQVersionedMessageConverter(MessageSerializer serializer)
{
    public object Read(string? typeName, byte[] body) =>
        typeName == null
            ? throw new UnreadableMessageException(UnreadableMessageException.UnknownType, "the message has no type header")
            : serializer.Read(typeName, body);
}
