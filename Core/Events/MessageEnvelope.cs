using Core.Messaging;

namespace Core.Events;

public record MessageMetadata(
    string MessageId,
    string CorrelationId,
    string CausationId,
    string? CustomerId,
    PropagationContext? PropagationContext,
    string? StreamId = null,
    ulong? StreamPosition = null,
    ulong? LogPosition = null
)
{
    public static MessageMetadata Of(MessageValues values) =>
        new(values.MessageId, values.CorrelationId, values.CausationId, values.CustomerId, values.PropagationContext);
}

public interface IMessageEnvelope
{
    object Message { get; }
    MessageMetadata Metadata { get; init; }
}

public record MessageEnvelope<T>(
    T Message,
    MessageMetadata Metadata
): IMessageEnvelope where T : notnull
{
    object IMessageEnvelope.Message => Message;
}

public static class MessageEnvelope
{
    public static IMessageEnvelope From(object message, MessageMetadata metadata)
    {
        //TODO: Get rid of reflection!
        var type = typeof(MessageEnvelope<>).MakeGenericType(message.GetType());
        return (IMessageEnvelope)Activator.CreateInstance(type, message, metadata)!;
    }

    public static MessageEnvelope<T> From<T>(T message) where T : notnull =>
        new(message, MessageMetadata.Of(MessageContext.Inherit()));
}
