using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Payments.Authorization;

public class ScheduledAuthorizationExpiryWorker(
    AuthorizationExpiryWorker worker,
    TimeProvider timeProvider,
    IOptions<WorkersOptions> workers,
    ILogger<ScheduledAuthorizationExpiryWorker> logger
): BackgroundService
{
    public Task HandleAll(CancellationToken ct) =>
        worker.Handle(timeProvider.GetUtcNow(), ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(workers.Value.Interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await HandleAll(stoppingToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                logger.LogError(failure, "{Worker} failed", nameof(ScheduledAuthorizationExpiryWorker));
            }
        }
    }
}
