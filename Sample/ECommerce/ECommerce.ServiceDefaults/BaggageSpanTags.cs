using System.Diagnostics;
using Core.Messaging;
using OpenTelemetry;

namespace ECommerce.ServiceDefaults;

public sealed class BaggageSpanTags: BaseProcessor<Activity>
{
    private static readonly string[] Fields =
        [MessageContext.CorrelationId, MessageContext.CausationId, MessageContext.CustomerId];

    public override void OnStart(Activity activity)
    {
        foreach (var field in Fields)
            if (Baggage.GetBaggage(field) is { } value)
                activity.SetTag(field, value);
    }
}
