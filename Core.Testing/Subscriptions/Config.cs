using Core.Marten.Subscriptions;
using Microsoft.Extensions.DependencyInjection;

namespace Core.Testing.Subscriptions;

public static class Config
{
    public static IServiceCollection AddSubscriptionFaults(this IServiceCollection services, SubscriptionFaults faults) =>
        services
            .AddSingleton(faults)
            .AddScoped<MartenEventPublisher, FaultyMartenEventPublisher>();
}
