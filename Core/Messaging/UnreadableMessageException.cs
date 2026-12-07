namespace Core.Messaging;

public class UnreadableMessageException: Exception
{
    public const string UnknownType = "unknown";

    public UnreadableMessageException(string messageType, Exception innerException)
        : base($"Unable to read message of type {messageType}", innerException)
    {
    }

    public UnreadableMessageException(string messageType, string reason)
        : base($"Unable to read message of type {messageType}: {reason}")
    {
    }
}
