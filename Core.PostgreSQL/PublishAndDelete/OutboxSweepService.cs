using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Core.PostgreSQL.PublishAndDelete;

public class OutboxSweepService(
    OutboxSweep sweep,
    PublishAndDeleteOutboxOptions options,
    TimeProvider clock,
    ILogger<OutboxSweepService> logger
): BackgroundService
{
    private readonly CatchUpSignal signal = new(clock);

    public Task CaughtUp(CancellationToken ct) =>
        signal.CaughtUp(ct);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var (iteration, woken) = signal.Begin();
            var swept = false;
            try
            {
                await sweep.Sweep(stoppingToken).ConfigureAwait(false);
                swept = true;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception failure)
            {
                logger.LogError(failure, "Outbox sweep failed; it runs again in {Interval}", options.SweepInterval);
            }

            signal.End(iteration, swept);

            await signal.Wait(options.SweepInterval, woken, stoppingToken).ConfigureAwait(false);
        }
    }
}
