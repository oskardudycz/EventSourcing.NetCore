namespace Core.Messaging;

public record MessageValues(
    string MessageId,
    string CorrelationId,
    string CausationId,
    string? CustomerId,
    PropagationContext? PropagationContext
);
