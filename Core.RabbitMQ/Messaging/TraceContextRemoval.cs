using System.Diagnostics;
using Core.Messaging;

namespace Core.RabbitMQ.Messaging;

public sealed class TraceContextRemoval: DistributedContextPropagator
{
    public override IReadOnlyCollection<string> Fields => Current.Fields;

    public override void Inject(Activity? activity, object? carrier, PropagatorSetterCallback? setter)
    {
        if (MessageContext.SendsTraceContext)
            Current.Inject(activity, carrier, setter);
    }

    public override void ExtractTraceIdAndState(
        object? carrier,
        PropagatorGetterCallback? getter,
        out string? traceId,
        out string? traceState
    ) =>
        Current.ExtractTraceIdAndState(carrier, getter, out traceId, out traceState);

    public override IEnumerable<KeyValuePair<string, string?>>? ExtractBaggage(
        object? carrier,
        PropagatorGetterCallback? getter
    ) =>
        Current.ExtractBaggage(carrier, getter);
}
