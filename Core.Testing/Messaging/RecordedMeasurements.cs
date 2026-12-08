using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Core.OpenTelemetry;

namespace Core.Testing.Messaging;

public record RecordedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, object?> Tags);

public sealed class RecordedMeasurements: IDisposable
{
    private readonly ConcurrentQueue<RecordedMeasurement> recorded = new();
    private readonly MeterListener listener = new();

    public RecordedMeasurements()
    {
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == ActivitySourceProvider.DefaultSourceName)
                meterListener.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
            recorded.Enqueue(new RecordedMeasurement(
                instrument.Name,
                value,
                tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value)
            )));
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
            recorded.Enqueue(new RecordedMeasurement(
                instrument.Name,
                value,
                tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value)
            )));
        listener.Start();
    }

    public IReadOnlyList<RecordedMeasurement> Of(string instrument) =>
        recorded.Where(measurement => measurement.Instrument == instrument).ToList();

    public void Dispose() => listener.Dispose();
}
