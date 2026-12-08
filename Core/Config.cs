using Core.Messaging;

namespace Core;

public static class Config
{
    public static IServiceCollection AddCoreServices(this IServiceCollection services)
    {
        services
            .AllowResolvingKeyedServicesAsDictionary()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(ActivityScope.Instance)
            .AddQueryBus();

        services.AddHttpClient();

        services.TryAddScoped<IIdGenerator, NulloIdGenerator>();
        services.TryAddSingleton(sp => new MessageTypeMapper(sp.GetServices<MessageMapping>()));

        return services;
    }
}
