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

        for (var attempt = 0; ; attempt++)
        {
            var found = await find(ct).ConfigureAwait(false);
            var remaining = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), giveUpAt);

            if ((found != null && isReady(found)) || remaining <= TimeSpan.Zero)
                return found;

            var delay = TimeSpan.FromTicks(Math.Min(Delay.Ticks << Math.Min(attempt, 10), MaxDelay.Ticks))
                        + TimeSpan.FromTicks(Random.Shared.NextInt64(Delay.Ticks));

            await Task.Delay(delay < remaining ? delay : remaining, ct).ConfigureAwait(false);
        }
    }
}
