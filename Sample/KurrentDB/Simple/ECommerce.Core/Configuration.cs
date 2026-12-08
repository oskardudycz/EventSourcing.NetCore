using Core.Extensions;
using Core.KurrentDB;
using Core.KurrentDB.Subscriptions.Checkpoints.Postgres;
using Core.Messaging;
using Core.OpenTelemetry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Core;

public static class Configuration
{
    public static IServiceCollection AddCoreServices(
        this IServiceCollection services,
        IConfiguration configuration
    ) =>
        services
            .AllowResolvingKeyedServicesAsDictionary()
            .AddSingleton<IActivityScope, ActivityScope>()
            .AddMessageBus(configuration)
            .AddKurrentDB(configuration)
            .AddPostgresCheckpointing();
}
