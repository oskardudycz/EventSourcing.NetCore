namespace Core.Messaging;

public static class MessageFailureStrategy
{
    public enum Decision
    {
        Retry,
        DeadLetter
    }

    public static Decision RetryUnlessUnreadable(string messageType, object? message, Exception error)
    {
        for (var current = error; current != null; current = current.InnerException)
            if (current is UnreadableMessageException)
                return Decision.DeadLetter;

        return Decision.Retry;
    }
}
