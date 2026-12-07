namespace Core.Messaging;

public record MessageSubscription(
    string Queue,
    Type MessageType,
    Func<IServiceProvider, IMessageEnvelope, CancellationToken, Task> Handle
);
