namespace Core.Messaging;

public abstract record MessageSource
{
    public record InStream(string StreamId, ulong StreamPosition, ulong LogPosition, DateTimeOffset AppendedAt)
        : MessageSource;

    public record InQueue(string Queue): MessageSource;

    public record OnChannel(string Channel): MessageSource;

    public record Unrouted: MessageSource;
}
