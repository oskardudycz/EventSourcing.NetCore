using Marten;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ECommerce.Workshop;

public class SequenceGaps(
    WorkshopScenario scenario,
    IDocumentStore store,
    TimeProvider clock,
    ILogger<SequenceGaps> logger
): BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim handling = new(1, 1);
    private DateTimeOffset next = clock.GetUtcNow() + Every;

    public async Task HandleAll(CancellationToken ct)
    {
        await handling.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var now = clock.GetUtcNow();
            if (scenario.Scenario?.RollsBackAppends != true)
            {
                next = now + Every;
                return;
            }

            if (now < next)
                return;

            await RollBackAppends((int)((now - next) / Every) + 1, ct).ConfigureAwait(false);
            next = now + Every;
        }
        finally
        {
            handling.Release();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);

        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await HandleAll(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                logger.LogError(failure, "{Worker} failed", nameof(SequenceGaps));
            }
        }
    }

    private async Task RollBackAppends(int count, CancellationToken ct)
    {
        await using var connection = store.Storage.Database.CreateConnection();
        await connection.OpenAsync(ct).ConfigureAwait(false);

        for (var append = 0; append < count; append++)
        {
            await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"select nextval('{store.Options.Events.DatabaseSchemaName}.mt_events_sequence')";
            await command.ExecuteScalarAsync(ct).ConfigureAwait(false);
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
        }
    }
}
