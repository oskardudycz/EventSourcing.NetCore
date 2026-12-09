namespace Core.OpenTelemetry;

public static class EventStoreObservations
{
    private const string Operation = "eventdriven.eventstore.operation";
    private const string StreamName = "eventdriven.stream.name";
    private const string StreamVersionAfter = "eventdriven.stream.version.after";
    private const string ReadStatus = "eventdriven.eventstore.read.status";
    private const string ReadEventCount = "eventdriven.eventstore.read.event_count";
    private const string ReadEventTypes = "eventdriven.eventstore.read.event_types";
    private const string AppendStatus = "eventdriven.eventstore.append.status";
    private const string AppendBatchSize = "eventdriven.eventstore.append.batch_size";
    private const string EventType = "eventdriven.event.type";
    private static readonly string[] ReadStatuses = ["success", "failure"];
    private static readonly string[] AppendStatuses = ["success", "conflict", "failure"];

    private static readonly Meter Meter = new(ActivitySourceProvider.DefaultSourceName);

    private static readonly Histogram<double> Reading = Meter.CreateHistogram<double>(
        "eventdriven.eventstore.read", unit: "ms", description: "Measures how long reading a stream takes");

    private static readonly Histogram<double> Appending = Meter.CreateHistogram<double>(
        "eventdriven.eventstore.append", unit: "ms", description: "Measures how long appending to a stream takes");

    private static readonly Counter<long> Reads = Meter.CreateCounter<long>(
        "eventdriven.eventstore.read.count", description: "Stream reads, by status");

    private static readonly Counter<long> Appends = Meter.CreateCounter<long>(
        "eventdriven.eventstore.append.count", description: "Appends to streams, by status");

    private static readonly Counter<long> AppendedEvents = Meter.CreateCounter<long>(
        "eventdriven.event.appending.count", description: "Events appended, by type");

    public static async Task<IReadOnlyList<TEvent>> ObserveRead<TEvent>(
        string streamId,
        Func<TEvent, string> typeOf,
        Func<Task<IReadOnlyList<TEvent>>> read
    )
    {
        using var activity = ActivitySourceProvider.Instance.StartActivity("eventStore.readStream");
        activity?.SetTag(Operation, "readStream");
        activity?.SetTag(StreamName, streamId);
        var started = Stopwatch.GetTimestamp();
        var status = "failure";
        Exception? failure = null;

        try
        {
            var events = await read().ConfigureAwait(false);
            status = "success";
            activity?.SetTag(ReadEventCount, events.Count.ToString());
            activity?.SetTag(ReadEventTypes, string.Join(",", events.Select(typeOf).Distinct()));

            return events;
        }
        catch (Exception exception)
        {
            failure = exception;
            activity?.SetStatus(ActivityStatusCode.Error);
            activity?.AddException(exception);
            throw;
        }
        finally
        {
            activity?.SetTag(ReadStatus, status);
            Count(Reads, ReadStatus, ReadStatuses, status);
            Reading.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                new KeyValuePair<string, object?>(Operation, "readStream"),
                new KeyValuePair<string, object?>(ReadStatus, status),
                new KeyValuePair<string, object?>("error", failure?.GetType().Name ?? "none"));
        }
    }

    public static async Task ObserveAppend(
        string streamId,
        object[] events,
        long nextVersion,
        Func<Exception, bool> isConflict,
        Func<Task> append
    )
    {
        using var activity = ActivitySourceProvider.Instance.StartActivity("eventStore.appendToStream");
        activity?.SetTag(Operation, "appendToStream");
        activity?.SetTag(StreamName, streamId);
        activity?.SetTag(AppendBatchSize, events.Length.ToString());
        var started = Stopwatch.GetTimestamp();
        var status = "failure";
        Exception? failure = null;

        try
        {
            await append().ConfigureAwait(false);
            status = "success";
            activity?.SetTag(StreamVersionAfter, nextVersion.ToString());
            foreach (var @event in events)
                AppendedEvents.Add(1, new KeyValuePair<string, object?>(EventType, @event.GetType().Name));
        }
        catch (Exception exception)
        {
            failure = exception;
            status = isConflict(exception) ? "conflict" : "failure";
            if (status == "failure")
            {
                activity?.SetStatus(ActivityStatusCode.Error);
                activity?.AddException(exception);
            }
            throw;
        }
        finally
        {
            activity?.SetTag(AppendStatus, status);
            Count(Appends, AppendStatus, AppendStatuses, status);
            Appending.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                new KeyValuePair<string, object?>(Operation, "appendToStream"),
                new KeyValuePair<string, object?>(AppendStatus, status),
                new KeyValuePair<string, object?>("error", failure?.GetType().Name ?? "none"));
        }
    }

    private static void Count(Counter<long> counter, string statusTag, string[] statuses, string status)
    {
        foreach (var each in statuses)
            counter.Add(each == status ? 1 : 0, new KeyValuePair<string, object?>(statusTag, each));
    }
}
