namespace Core.Messaging;

public record InMemoryMessageBusOptions(bool ChecksRoutes)
{
    public static InMemoryMessageBusOptions From(IConfiguration configuration) =>
        new(configuration["Messaging:InMemory:Routes"] != "none");
}
