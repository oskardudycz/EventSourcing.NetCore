using System.Collections.Concurrent;
using System.Diagnostics;
using Core.OpenTelemetry;

namespace Core.Testing.Messaging;

public sealed class FinishedSpans: IDisposable
{
    private readonly ConcurrentQueue<Activity> finished = new();
    private readonly ActivityListener listener;

    public FinishedSpans()
    {
        listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == ActivitySourceProvider.DefaultSourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = finished.Enqueue
        };
        ActivitySource.AddActivityListener(listener);
    }

    public IReadOnlyList<Activity> All => finished.ToList();

    public void Dispose() => listener.Dispose();
}
