using Polly.Retry;

namespace Core.Projections;

public static class LongPolling
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMilliseconds(50);

    public static Task<TDocument?> RetryIfNotFound<TDocument>(
        Func<CancellationToken, Task<TDocument?>> find,
        TimeSpan deadline,
        CancellationToken ct,
        TimeProvider? timeProvider = null
    ) where TDocument : class =>
        RetryUntil(find, _ => true, deadline, ct, timeProvider);

    public static async Task<TDocument?> RetryUntil<TDocument>(
        Func<CancellationToken, Task<TDocument?>> find,
        Func<TDocument, bool> isReady,
        TimeSpan deadline,
        CancellationToken ct,
        TimeProvider? timeProvider = null
    ) where TDocument : class
    {
        var time = timeProvider ?? TimeProvider.System;
        var startedAt = time.GetTimestamp();

        var reads = new ResiliencePipelineBuilder<TDocument?> { TimeProvider = time }
            .AddRetry(new RetryStrategyOptions<TDocument?>
            {
                ShouldHandle = args => ValueTask.FromResult(
                    args.Outcome is { Exception: null, Result: var found }
                    && (found == null || !isReady(found))
                    && time.GetElapsedTime(startedAt) < deadline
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
