using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace ECommerce.ServiceDefaults;

public class AppStartedHealthCheck(IHostApplicationLifetime lifetime): IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default) =>
        Task.FromResult(lifetime.ApplicationStarted.IsCancellationRequested
            ? HealthCheckResult.Healthy("The app and its message bus have started")
            : HealthCheckResult.Unhealthy("The app and its message bus are still starting"));
}
