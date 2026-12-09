using Microsoft.Extensions.DependencyInjection;

namespace Core.Marten.Subscriptions.Faults;

public static class Config
{
    public static IServiceCollection AddSubscriptionFaults(this IServiceCollection services, SubscriptionFaults faults) =>
        services
            .AddSingleton(faults)
            .AddScoped<MartenEventPublisher, FaultyMartenEventPublisher>();
}
