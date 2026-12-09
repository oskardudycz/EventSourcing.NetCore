namespace Core.Messaging;

public static class MessagingMetrics
{
    public const string SentMessages = "messaging.client.sent.messages";
    public const string ProcessDuration = "messaging.process.duration";

    private static readonly Meter Meter = new(ActivitySourceProvider.DefaultSourceName);

    private static readonly Counter<long> SentCounter = Meter.CreateCounter<long>(
        SentMessages,
        description: "Counts the messages sent to a channel, with the error type of those that failed");

    private static readonly Histogram<double> ProcessingDuration = Meter.CreateHistogram<double>(
        ProcessDuration,
        unit: "s",
        description: "Measures how long a queue's consumer takes to handle a message, with the error type of those that failed");

    public static async Task Sending(string channel, Func<Task> sending)
    {
        try
        {
            await sending().ConfigureAwait(false);
            SentCounter.Add(1, Destination(channel));
        }
        catch (Exception failure)
        {
            SentCounter.Add(1, Destination(channel), ErrorType(failure));
            throw;
        }
    }

    public static async Task Processing(string? queue, Func<Task> handling)
    {
        if (queue == null)
        {
            await handling().ConfigureAwait(false);
            return;
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            await handling().ConfigureAwait(false);
            ProcessingDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, Destination(queue));
        }
        catch (Exception failure)
        {
            ProcessingDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, Destination(queue), ErrorType(failure));
            throw;
        }
    }

    private static KeyValuePair<string, object?> Destination(string name) => new("messaging.destination.name", name);

    private static KeyValuePair<string, object?> ErrorType(Exception failure) =>
        new("error.type", failure.GetType().FullName);
}
