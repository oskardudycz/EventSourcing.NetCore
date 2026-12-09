namespace Core.PostgreSQL;

public sealed class CatchUpSignal(TimeProvider clock)
{
    private readonly Lock gate = new();
    private CancellationTokenSource wake = new();
    private TaskCompletionSource ended = NewSignal();
    private long started;
    private long idleThrough;
    private long stillFailing;

    public (long Iteration, CancellationToken Woken) Begin()
    {
        lock (gate)
            return (++started, wake.Token);
    }

    public void End(long iteration, bool idle)
    {
        lock (gate)
        {
            if (idle)
                idleThrough = iteration;
            Pulse();
        }
    }

    public void StillFailing()
    {
        lock (gate)
        {
            stillFailing++;
            Pulse();
        }
    }

    public async Task Wait(TimeSpan interval, CancellationToken woken, CancellationToken ct)
    {
        using var wokenOrStopped = CancellationTokenSource.CreateLinkedTokenSource(woken, ct);
        try
        {
            await Task.Delay(interval, clock, wokenOrStopped.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    public Task CaughtUp(CancellationToken ct) =>
        CaughtUp(() => true, ct);

    public async Task CaughtUp(Func<bool> reached, CancellationToken ct)
    {
        long target, failuresBefore;
        lock (gate)
            (target, failuresBefore) = (started, stillFailing);

        while (true)
        {
            Task next;
            CancellationTokenSource waking;
            lock (gate)
            {
                if (stillFailing > failuresBefore || (idleThrough > target && reached()))
                    return;

                next = ended.Task;
                waking = wake;
                wake = new CancellationTokenSource();
            }

            await waking.CancelAsync().ConfigureAwait(false);
            await next.WaitAsync(ct).ConfigureAwait(false);
        }
    }

    private void Pulse()
    {
        ended.TrySetResult();
        ended = NewSignal();
    }

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}
