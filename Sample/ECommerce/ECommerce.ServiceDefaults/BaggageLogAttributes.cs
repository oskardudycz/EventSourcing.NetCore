using Core.Messaging;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace ECommerce.ServiceDefaults;

public sealed class BaggageLogAttributes: BaseProcessor<LogRecord>
{
    private static readonly string[] Fields =
        [MessageContext.CorrelationId, MessageContext.CausationId, MessageContext.CustomerId];

    public override void OnEnd(LogRecord record)
    {
        var baggage = Fields
            .Select(field => (field, value: Baggage.GetBaggage(field)))
            .Where(item => item.value != null)
            .Select(item => new KeyValuePair<string, object?>(item.field, item.value))
            .ToList();

        if (baggage.Count == 0)
            return;

        record.Attributes = [.. record.Attributes ?? [], .. baggage];
    }
}
