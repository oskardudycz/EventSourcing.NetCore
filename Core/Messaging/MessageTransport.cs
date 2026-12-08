namespace Core.Messaging;

public record MessageTransport(string Name, Type BusType, Action<IServiceCollection>? Register = null);
