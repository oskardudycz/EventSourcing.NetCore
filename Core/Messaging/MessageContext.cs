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
    private const string ProcessorTypeAttribute = "eventdriven.processor.type";
    private const string ProcessorNameAttribute = "eventdriven.processor.name";
    private const string ProcessorType = "processor";

    private static readonly Histogram<double> ProcessorHandling =
        new Meter(ActivitySourceProvider.DefaultSourceName).CreateHistogram<double>(
            "eventdriven.processor.handle",
            unit: "s",
            description: "Measures how long a processor takes to handle a message");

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
            ? values with { MessageId = DerivedId(handledMessageId, typeName, position) }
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

    public static async Task Handle(string stepName, MessageMetadata metadata, Func<Task> handling)
    {
        using var step = StartStep(stepName, metadata);
        step?.SetTag(MessageIdAttribute, metadata.MessageId);
        step?.SetTag(CorrelationIdAttribute, metadata.CorrelationId);
        step?.SetTag(CausationIdAttribute, metadata.CausationId);

        using var customer = WithBaggage((CustomerId, metadata.CustomerId));
        using var handled = Handling(metadata.MessageId, metadata.CorrelationId);

        await Observe(step, handling).ConfigureAwait(false);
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
                Stopwatch.GetElapsedTime(started).TotalSeconds,
                new KeyValuePair<string, object?>(ProcessorTypeAttribute, ProcessorType),
                new KeyValuePair<string, object?>(ProcessorNameAttribute, processorName)
            );
        }
    }

    public static IDisposable Continuing(string stepName, MessageMetadata lastEvent)
    {
        var handledMessageId = BaggageOf(HandledMessageId);
        var step = StartStep(stepName, lastEvent);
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

    public static MessageMetadata Received(string messageId, MessageSource source)
    {
        var correlationId = BaggageOf(CorrelationId) ?? NewId();

        return new MessageMetadata(
            messageId,
            correlationId,
            BaggageOf(CausationId) ?? correlationId,
            BaggageOf(CustomerId),
            TelemetryPropagator.GetPropagationContext(),
            source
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

    private static string DerivedId(string handledMessageId, string typeName, int position)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes($"{handledMessageId}:{typeName}:{position}"));
        hash[6] = (byte)((hash[6] & 0x0f) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);

        return new Guid(hash, bigEndian: true).ToString();
    }

    private static string NewId() =>
        Guid.CreateVersion7().ToString();

    private sealed class Scope(Action close): IDisposable
    {
        public void Dispose() => close();
    }
}
