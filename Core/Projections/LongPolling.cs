using Polly.Retry;

namespace Core.Projections;

public static class LongPolling
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMilliseconds(50);

    public static Task<TDocument?> RetryIfNotFound<TDocument>(
        Func<CancellationToken, Task<TDocument?>> find,
        TimeSpan deadline,
        CancellationToken ct
    ) where TDocument : class =>
        RetryUntil(find, _ => true, deadline, ct);

    public static async Task<TDocument?> RetryUntil<TDocument>(
        Func<CancellationToken, Task<TDocument?>> find,
        Func<TDocument, bool> isReady,
        TimeSpan deadline,
        CancellationToken ct
    ) where TDocument : class
    {
        var giveUpAt = Stopwatch.GetTimestamp() + (long)(deadline.TotalSeconds * Stopwatch.Frequency);

        var reads = new ResiliencePipelineBuilder<TDocument?>()
            .AddRetry(new RetryStrategyOptions<TDocument?>
            {
                ShouldHandle = args => ValueTask.FromResult(
                    args.Outcome is { Exception: null, Result: var found }
                    && (found == null || !isReady(found))
                    && Stopwatch.GetTimestamp() < giveUpAt
                ),
                MaxRetryAttempts = int.MaxValue,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = Delay,
                MaxDelay = MaxDelay
            })
            .Build();

        return await reads.ExecuteAsync(async token => await find(token).ConfigureAwait(false), ct)
            .ConfigureAwait(false);
    }
}
