namespace Core.Messaging;

public record MessageQueue(string Name, string Channel, string RoutingPattern);
