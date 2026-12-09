using Core.Messaging;
using Core.OpenTelemetry;
using Core.PostgreSQL.OffsetBased;
using Core.PostgreSQL.PublishAndDelete;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace Core.PostgreSQL;

public static class Config
{
    public static IServiceCollection AddPublishAndDeleteOutbox(
        this IServiceCollection services,
        Action<PublishAndDeleteOutboxOptions>? configure = null
    )
    {
        var options = new PublishAndDeleteOutboxOptions();
        configure?.Invoke(options);

        services
            .AddOutboxTable(options.Schema, options.CreateSchema, withProcessors: false)
            .AddSingleton(options)
            .AddSingleton<OutboxPublisher>()
            .AddSingleton<OutboxSweep>()
            .AddScoped(sp => new PostgreSQLOutbox(
                sp.GetRequiredService<MessageSerializer>(),
                sp.GetRequiredService<OutboxTable>(),
                sp.GetRequiredService<NpgsqlDataSource>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<OutboxPublisher>()
            ));

        return services;
    }

    public static IServiceCollection AddOutboxSweepService(this IServiceCollection services) =>
        services
            .AddSingleton<OutboxSweepService>()
            .AddHostedService(sp => sp.GetRequiredService<OutboxSweepService>());

    public static IServiceCollection AddOffsetBasedOutbox(
        this IServiceCollection services,
        Action<OffsetBasedOutboxOptions>? configure = null
    )
    {
        var options = new OffsetBasedOutboxOptions();
        configure?.Invoke(options);

        return services
            .AddOutboxTable(options.Schema, options.CreateSchema, withProcessors: true)
            .AddSingleton(options)
            .AddSingleton(sp => new ProcessorsTable(
                options.Schema,
                sp.GetRequiredService<NpgsqlDataSource>(),
                options.InstanceId,
                sp.GetRequiredService<TimeProvider>()
            ))
            .AddSingleton<OutboxProcessors>()
            .AddSingleton<OffsetBasedConsumer>()
            .AddHostedService(sp => sp.GetRequiredService<OffsetBasedConsumer>())
            .AddScoped(sp => new PostgreSQLOutbox(
                sp.GetRequiredService<MessageSerializer>(),
                sp.GetRequiredService<OutboxTable>(),
                sp.GetRequiredService<NpgsqlDataSource>(),
                sp.GetRequiredService<TimeProvider>()
            ));
    }

    public static IServiceCollection AddOutboxProcessor(this IServiceCollection services, OutboxProcessor processor) =>
        services.AddSingleton(processor);

    private static IServiceCollection AddOutboxTable(
        this IServiceCollection services,
        string schema,
        bool createSchema,
        bool withProcessors
    )
    {
        TelemetryPropagator.UseDefaultCompositeTextMapPropagator();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(sp => new MessageTypeMapper(sp.GetServices<MessageMapping>()));
        services.TryAddSingleton(sp => new MessageSerializer(sp.GetRequiredService<MessageTypeMapper>()));
        services.AddSingleton(new OutboxTable(schema));

        if (createSchema)
            services.AddHostedService(sp => new OutboxSchemaCreation(
                sp.GetRequiredService<NpgsqlDataSource>(),
                sp.GetRequiredService<OutboxTable>(),
                withProcessors
            ));

        return services;
    }
}
