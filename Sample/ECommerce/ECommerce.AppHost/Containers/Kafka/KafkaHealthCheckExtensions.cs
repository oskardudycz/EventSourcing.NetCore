using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Aspire.Hosting;

public static class KafkaHealthCheckExtensions
{
    public static IResourceBuilder<KafkaServerResource> WithHealthCheck(this IResourceBuilder<KafkaServerResource> builder)
    {
        var producingHealthChecks = builder.Resource.Annotations
            .OfType<ApplicationModel.HealthCheckAnnotation>()
            .ToList();
        foreach (var healthCheck in producingHealthChecks)
            builder.Resource.Annotations.Remove(healthCheck);

        string? bootstrapServers = null;
        builder.ApplicationBuilder.Eventing.Subscribe<ConnectionStringAvailableEvent>(builder.Resource,
            async (_, ct) => bootstrapServers = await builder.Resource.ConnectionStringExpression.GetValueAsync(ct));

        var healthCheckKey = $"{builder.Resource.Name}_broker_check";
        builder.ApplicationBuilder.Services.AddHealthChecks().AddCheck(healthCheckKey, () =>
        {
            using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = bootstrapServers })
                .Build();
            admin.GetMetadata(TimeSpan.FromSeconds(5));
            return HealthCheckResult.Healthy();
        });

        return builder.WithHealthCheck(healthCheckKey);
    }
}
