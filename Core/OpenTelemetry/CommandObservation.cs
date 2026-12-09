using Core.Messaging;

namespace Core.OpenTelemetry;

public sealed class CommandObservation: IDisposable
{
    private const string CommandType = "eventdriven.command.type";
    private const string CommandStatus = "eventdriven.command.status";
    private const string EventCount = "eventdriven.command.event_count";
    private const string EventTypes = "eventdriven.command.event_types";
    private const string StreamName = "eventdriven.stream.name";
    private const string StreamVersionBefore = "eventdriven.stream.version.before";
    private const string StreamVersionAfter = "eventdriven.stream.version.after";
    private const string CorrelationIdAttribute = "messaging.message.correlation_id";
    private const string CausationIdAttribute = "messaging.message.causation_id";

    private static readonly Meter Meter = new(ActivitySourceProvider.DefaultSourceName);

    private static readonly Histogram<double> Handling = Meter.CreateHistogram<double>(
        "eventdriven.command.handle",
        unit: "ms",
        description: "Measures how long handling a command takes");

    private static readonly Counter<long> HandledCommands = Meter.CreateCounter<long>(
        "eventdriven.command.handling.count",
        description: "Commands handled, by type and status");

    private readonly string commandType;
    private readonly Activity? activity;
    private readonly long started = Stopwatch.GetTimestamp();
    private Exception? failure;

    private CommandObservation(string commandType, string streamName, long versionBefore)
    {
        this.commandType = commandType;
        activity = ActivitySourceProvider.Instance.StartActivity("command.handle");
        activity?.SetTag(CommandType, commandType);
        activity?.SetTag(StreamName, streamName);
        activity?.SetTag(StreamVersionBefore, versionBefore.ToString());
        if (Baggage.GetBaggage(MessageContext.CorrelationId) is { } correlationId)
            activity?.SetTag(CorrelationIdAttribute, correlationId);
        if (Baggage.GetBaggage(MessageContext.CausationId) is { } causationId)
            activity?.SetTag(CausationIdAttribute, causationId);
    }

    public static CommandObservation Start(object command, string streamName, long versionBefore) =>
        new(command.GetType().Name, streamName, versionBefore);

    public void Decided(object[] events)
    {
        activity?.SetTag(EventCount, events.Length.ToString());
        activity?.SetTag(EventTypes, string.Join(",", events.Select(@event => @event.GetType().Name).Distinct()));
    }

    public long Handled(long versionAfter)
    {
        activity?.SetTag(StreamVersionAfter, versionAfter.ToString());
        return versionAfter;
    }

    public void Failed(Exception exception)
    {
        failure = exception;
        activity?.SetStatus(ActivityStatusCode.Error);
        activity?.AddException(exception);
    }

    public void Dispose()
    {
        var status = failure == null ? "success" : "failure";
        activity?.SetTag(CommandStatus, status);

        Handling.Record(
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            new KeyValuePair<string, object?>(CommandType, commandType),
            new KeyValuePair<string, object?>(CommandStatus, status),
            new KeyValuePair<string, object?>("error", failure?.GetType().Name ?? "none")
        );
        HandledCommands.Add(failure == null ? 1 : 0, CommandTagsOf("success"));
        HandledCommands.Add(failure == null ? 0 : 1, CommandTagsOf("failure"));

        activity?.Dispose();
    }

    private TagList CommandTagsOf(string status) =>
        new() { { CommandType, commandType }, { CommandStatus, status } };
}
