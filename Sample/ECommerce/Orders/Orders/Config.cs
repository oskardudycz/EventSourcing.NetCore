using Core.Marten;
using JasperFx.Events;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Orders.Orders;

namespace Orders;

public static class Config
{
    public static IServiceCollection AddOrdersModule(this IServiceCollection services, IConfiguration config) =>
        services
            .AddMarten(config, options =>
            {
                options.Projections.DaemonLockId = 44444;
                options.ConfigureOrders();
                options.DisableNpgsqlLogging = true;
                options.Events.StreamIdentity = StreamIdentity.AsGuid;
            })
            .UseNpgsqlDataSource()
            .Services
            .AddOrders();
}
