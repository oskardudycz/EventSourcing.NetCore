using System.Diagnostics;
using Core.Configuration;
using Core.Ids;
using Core.Marten.Ids;
using Core.Marten.Subscriptions;
using JasperFx;
using JasperFx.Events;
using JasperFx.Events.Daemon;
using JasperFx.OpenTelemetry;
using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Weasel.Core;

namespace Core.Marten;

public class MartenConfig
{
    private const string DefaultSchema = "public";

    public string ConnectionString { get; set; } = null!;

    public string WriteModelSchema { get; set; } = DefaultSchema;
    public string ReadModelSchema { get; set; } = DefaultSchema;

    public bool ShouldRecreateDatabase { get; set; } = false;

    public DaemonMode DaemonMode { get; set; } = DaemonMode.Solo;

    public bool UseMetadata = true;

    public TimeSpan SubscriptionRetryInterval { get; set; } = TimeSpan.FromSeconds(1);
}

public static class MartenConfigExtensions
{
    private const string DefaultConfigKey = "EventStore";

    public static MartenServiceCollectionExtensions.MartenConfigurationExpression AddMarten(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<StoreOptions>? configureOptions = null,
        string configKey = DefaultConfigKey,
        bool disableAsyncDaemon = false
    ) =>
        services.AddMarten(
            configuration.GetRequiredConfig<MartenConfig>(configKey),
            configureOptions,
            disableAsyncDaemon
        );

    public static MartenServiceCollectionExtensions.MartenConfigurationExpression AddMarten(
        this IServiceCollection services,
        MartenConfig martenConfig,
        Action<StoreOptions>? configureOptions = null,
        bool disableAsyncDaemon = false
    )
    {
        var config = services
            .AddSingleton(martenConfig)
            .AddScoped<IIdGenerator, UUIDv7IdGenerator>()
            .AddMarten(sp =>
            {
                var dataSource = sp.GetService<NpgsqlDataSource>();
                if (dataSource != null)
                    martenConfig.ConnectionString = dataSource.ConnectionString;

                return SetStoreOptions(martenConfig, configureOptions);
            })
            .BuildSessionsWith<MessageContextSessionFactory>()
            .ApplyAllDatabaseChangesOnStartup();

        if (!disableAsyncDaemon)
        {
            //.OptimizeArtifactWorkflow()
            config.AddAsyncDaemon(martenConfig.DaemonMode)
                .AddSubscriptionWithServices<MartenEventPublisher>(ServiceLifetime.Scoped);
        }

        return config;
    }

    public static NpgsqlDataSourceBuilder TracingOnlyAppWork(this NpgsqlDataSourceBuilder builder) =>
        builder.ConfigureTracing(tracing => tracing
            .ConfigureCommandFilter(_ => IsInAppSpan())
            .ConfigureBatchFilter(_ => IsInAppSpan()));

    private static bool IsInAppSpan() =>
        Activity.Current is { Source.Name: not "Marten" };

    private static StoreOptions SetStoreOptions(
        MartenConfig martenConfig,
        Action<StoreOptions>? configureOptions = null
    )
    {
        var options = new StoreOptions();
        options.Connection(new NpgsqlDataSourceBuilder(martenConfig.ConnectionString).TracingOnlyAppWork().Build());
        options.AutoCreateSchemaObjects = AutoCreate.CreateOrUpdate;

        var schemaName = Environment.GetEnvironmentVariable("SchemaName");
        options.Events.DatabaseSchemaName = schemaName ?? martenConfig.WriteModelSchema;
        options.DatabaseSchemaName = schemaName ?? martenConfig.ReadModelSchema;

        options.UseSystemTextJsonForSerialization(
            EnumStorage.AsString
        );

        options.Events.StreamIdentity = StreamIdentity.AsString;

        options.Projections.Errors.SkipApplyErrors = false;
        options.Projections.Errors.SkipSerializationErrors = false;
        options.Projections.Errors.SkipUnknownEvents = false;

        if (martenConfig.UseMetadata)
        {
            options.Events.MetadataConfig.CausationIdEnabled = true;
            options.Events.MetadataConfig.CorrelationIdEnabled = true;
            options.Events.MetadataConfig.HeadersEnabled = true;
        }

        // Turn on Otel tracing for connection activity, and
        // also tag events to each span for all the Marten "write"
        // operations
        options.OpenTelemetry.TrackConnections = TrackLevel.Normal;

        // This opts into exporting a counter just on the number
        // of events being appended. Kinda a duplication
        options.OpenTelemetry.TrackEventCounters();

        configureOptions?.Invoke(options);

        return options;
    }
}
