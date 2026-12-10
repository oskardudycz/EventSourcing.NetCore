using System.Security.Cryptography;
using System.Text;

namespace Core.Messaging;

public static class MessageContext
{
    public const string CorrelationId = "correlationId";
    public const string CausationId = "causationId";
    public const string CustomerId = "customerId";
    public const string HandledMessageId = "handledMessageId";
    private const string MessageIdAttribute = "messaging.message.id";
    private const string CorrelationIdAttribute = "messaging.message.correlation_id";
    private const string CausationIdAttribute = "messaging.message.causation_id";
    private const string DestinationNameAttribute = "messaging.destination.name";
    private const string ProcessorTypeAttribute = "eventdriven.processor.type";
    private const string ProcessorNameAttribute = "eventdriven.processor.name";
    private const string ProcessorType = "processor";

    private static readonly Dictionary<string, string> ProcessorVerbs = new()
    {
        ["projection"] = "project",
        ["forwarder"] = "forward",
        ["reactor"] = "react"
    };

    private static readonly Histogram<double> ProcessorHandling =
        new Meter(ActivitySourceProvider.DefaultSourceName).CreateHistogram<double>(
            "eventdriven.processor.handle",
            unit: "ms",
            description: "Measures how long a processor takes to handle a message");

    private static readonly AsyncLocal<BatchPosition?> CurrentBatchPosition = new();
    private static readonly AsyncLocal<bool> TraceContextRemoved = new();

    public static bool SendsTraceContext => !TraceContextRemoved.Value;

    public static IDisposable PublishingAtBatchPosition(int position)
    {
        var before = CurrentBatchPosition.Value;
        if (BaggageOf(HandledMessageId) is { } handledMessageId)
            CurrentBatchPosition.Value = new BatchPosition(handledMessageId, position);

        return new Scope(() => CurrentBatchPosition.Value = before);
    }

    public static IDisposable WithoutTraceContext()
    {
        var before = TraceContextRemoved.Value;
        TraceContextRemoved.Value = true;

        return new Scope(() => TraceContextRemoved.Value = before);
    }

    public static IDisposable OutsideOfTheTrace()
    {
        var before = Activity.Current;
        Activity.Current = null;

        return new Scope(() => Activity.Current = before);
    }

    public static MessageValues Inherit()
    {
        var correlationId = BaggageOf(CorrelationId) ?? NewId();

        return new MessageValues(
            NewId(),
            correlationId,
            BaggageOf(CausationId) ?? correlationId,
            BaggageOf(CustomerId),
            TelemetryPropagator.GetPropagationContext()
        );
    }

    public static MessageValues InheritForPublished(string typeName, int position)
    {
        var values = Inherit();
        var handledMessageId = BaggageOf(HandledMessageId);

        return handledMessageId != null
            ? values with { MessageId = DerivedId(handledMessageId, typeName, PositionInBatch(handledMessageId, position)) }
            : values;
    }

    public static IDisposable Handling(string messageId, string correlationId) =>
        WithBaggage((HandledMessageId, messageId), (CorrelationId, correlationId), (CausationId, messageId));

    public static IDisposable Publishing(MessageValues values) =>
        Publishing(values.CorrelationId, values.CausationId, values.CustomerId);

    public static IDisposable Publishing(string correlationId, string causationId, string? customerId) =>
        WithBaggage((CorrelationId, correlationId), (CausationId, causationId), (CustomerId, customerId));

    public static IDisposable ForCustomer(string customerId) =>
        WithBaggage((CustomerId, customerId));

    public static async Task Handle(
        string stepName,
        MessageMetadata metadata,
        Func<Task> handling,
        string? queue = null
    )
    {
        using var customer = WithBaggage((CustomerId, metadata.CustomerId));
        using var step = StartStep(stepName, metadata);
        step?.SetTag(MessageIdAttribute, metadata.MessageId);
        step?.SetTag(CorrelationIdAttribute, metadata.CorrelationId);
        step?.SetTag(CausationIdAttribute, metadata.CausationId);
        step?.SetTag(DestinationNameAttribute, queue);

        using var handled = Handling(metadata.MessageId, metadata.CorrelationId);

        await MessagingMetrics.Processing(queue, () => Observe(step, handling)).ConfigureAwait(false);
    }

    public static async Task Process(string processorName, Func<Task> handling)
    {
        using var step = ActivitySourceProvider.Instance.StartActivity(
            $"process {processorName}",
            ActivityKind.Internal
        );
        step?.SetTag(ProcessorTypeAttribute, ProcessorType);
        step?.SetTag(ProcessorNameAttribute, processorName);
        var started = Stopwatch.GetTimestamp();

        try
        {
            await Observe(step, handling).ConfigureAwait(false);
        }
        finally
        {
            ProcessorHandling.Record(
                Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                new KeyValuePair<string, object?>(ProcessorTypeAttribute, ProcessorType),
                new KeyValuePair<string, object?>(ProcessorNameAttribute, processorName)
            );
        }
    }

    public static async Task ProcessBatch(
        string processorType,
        string processorName,
        IMessageEnvelope[] messages,
        Func<Task> handling
    )
    {
        var links = messages
            .Select(message => message.Metadata.PropagationContext?.ActivityContext ?? default)
            .Where(created => created != default)
            .Distinct()
            .Select(created => new ActivityLink(created))
            .ToList();

        using var step = ActivitySourceProvider.Instance.StartActivity(
            $"{VerbOf(processorType)} {processorName}",
            ActivityKind.Internal,
            default(ActivityContext),
            links: links
        );
        step?.SetTag(ProcessorTypeAttribute, processorType);
        step?.SetTag(ProcessorNameAttribute, processorName);
        var started = Stopwatch.GetTimestamp();

        try
        {
            await Observe(step, handling).ConfigureAwait(false);
        }
        finally
        {
            ProcessorHandling.Record(
                Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                new KeyValuePair<string, object?>(ProcessorTypeAttribute, processorType),
                new KeyValuePair<string, object?>(ProcessorNameAttribute, processorName)
            );
        }
    }

    public static IDisposable Applying(string processorType, string processorName, IMessageEnvelope message)
    {
        var created = message.Metadata.PropagationContext?.ActivityContext ?? default;
        var batch = Activity.Current?.Context ?? default;

        var step = ActivitySourceProvider.Instance.StartActivity(
            $"{VerbOf(processorType)} {processorName}",
            ActivityKind.Internal,
            created,
            links: created != default && batch != default ? [new ActivityLink(batch)] : null
        );
        step?.SetTag(ProcessorTypeAttribute, processorType);
        step?.SetTag(ProcessorNameAttribute, processorName);
        step?.SetTag(MessageIdAttribute, message.Metadata.MessageId);
        step?.SetTag(CorrelationIdAttribute, message.Metadata.CorrelationId);
        step?.SetTag(CausationIdAttribute, message.Metadata.CausationId);

        return new Scope(() => step?.Dispose());
    }

    private static string VerbOf(string processorType) =>
        ProcessorVerbs.GetValueOrDefault(processorType, "process");

    public static IDisposable NewFlow(string stepName)
    {
        var ambient = Activity.Current;
        Activity.Current = null;
        var step = ActivitySourceProvider.Instance.StartActivity(
            stepName,
            ActivityKind.Internal,
            default(ActivityContext),
            links: ambient is { } work ? [new ActivityLink(work.Context)] : null
        );

        return new Scope(() =>
        {
            step?.Dispose();
            Activity.Current = ambient;
        });
    }

    public static IDisposable Continuing(string stepName, MessageMetadata lastEvent)
    {
        var handledMessageId = BaggageOf(HandledMessageId);
        var ambient = Activity.Current?.Context;
        var step = ActivitySourceProvider.Instance.StartActivity(
            stepName,
            ActivityKind.Internal,
            lastEvent.PropagationContext?.ActivityContext ?? default,
            links: ambient is { } work ? [new ActivityLink(work)] : null
        );
        step?.SetTag(CorrelationIdAttribute, lastEvent.CorrelationId);
        if (handledMessageId != null)
            step?.SetTag(MessageIdAttribute, handledMessageId);

        var customer = WithBaggage((CustomerId, lastEvent.CustomerId));
        var message = handledMessageId != null
            ? Handling(handledMessageId, lastEvent.CorrelationId)
            : WithBaggage((CorrelationId, lastEvent.CorrelationId), (CausationId, lastEvent.CorrelationId));

        return new Scope(() =>
        {
            message.Dispose();
            customer.Dispose();
            step?.Dispose();
        });
    }

    public static MessageMetadata Received(string messageId)
    {
        var correlationId = BaggageOf(CorrelationId) ?? NewId();

        return new MessageMetadata(
            messageId,
            correlationId,
            BaggageOf(CausationId) ?? correlationId,
            BaggageOf(CustomerId),
            TelemetryPropagator.GetPropagationContext()
        );
    }

    private static async Task Observe(Activity? step, Func<Task> handling)
    {
        try
        {
            await handling().ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            step?.SetStatus(ActivityStatusCode.Error);
            step?.AddException(failure);
            throw;
        }
    }

    private static Activity? StartStep(string stepName, MessageMetadata metadata) =>
        ActivitySourceProvider.Instance.StartActivity(
            stepName,
            ActivityKind.Internal,
            metadata.PropagationContext?.ActivityContext ?? default
        );

    private static IDisposable WithBaggage(params (string Name, string? Value)[] items)
    {
        var before = Baggage.Current;
        var baggage = before;
        foreach (var (name, value) in items)
            if (value != null)
                baggage = baggage.SetBaggage(name, value);
        Baggage.Current = baggage;

        return new Scope(() => Baggage.Current = before);
    }

    private static string? BaggageOf(string name) =>
        Baggage.Current.GetBaggage(name);

    private static int PositionInBatch(string handledMessageId, int position) =>
        CurrentBatchPosition.Value is { } batch && batch.HandledMessageId == handledMessageId
            ? batch.Position + position
            : position;

    private static string DerivedId(string handledMessageId, string typeName, int position)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes($"{handledMessageId}:{typeName}:{position}"));
        hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);

        return new Guid(hash, bigEndian: true).ToString();
    }

    private static string NewId() =>
        Guid.CreateVersion7().ToString();

    private sealed record BatchPosition(string HandledMessageId, int Position);

    private sealed class Scope(Action close): IDisposable
    {
        public void Dispose() => close();
    }
}
