namespace Core.Messaging;

public static class DeadLetterCount
{
    public const string Name = "messaging.dead_lettered";

    private static readonly Counter<long> Counter =
        new Meter(ActivitySourceProvider.DefaultSourceName).CreateCounter<long>(
            Name,
            description: "Counts the messages a consumer moved to its dead-letter destination");

    public static void Add(MessageSerializer serializer, string? typeName, string queue) =>
        Add(typeName != null && serializer.IsKnown(typeName) ? typeName : UnreadableMessageException.UnknownType, queue);

    public static void Add(string typeName, string destination) =>
        Counter.Add(1,
            new KeyValuePair<string, object?>("message.type", typeName),
            new KeyValuePair<string, object?>("messaging.destination.name", destination));
}
