using System.Text.Json.Serialization;

namespace SmartHome.Temperature.TemperatureMeasurements.StartingTemperatureMeasurement;

public class TemperatureMeasurementStarted
{
    public Guid MeasurementId { get; }
    public DateTimeOffset StartedAt { get; }

    [JsonConstructor]
    private TemperatureMeasurementStarted(Guid measurementId, DateTimeOffset startedAt)
    {
        MeasurementId = measurementId;
        StartedAt = startedAt;
    }

    public static TemperatureMeasurementStarted Create(Guid measurementId)
    {
        if (measurementId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(measurementId));
        }

        return new TemperatureMeasurementStarted(measurementId, DateTimeOffset.UtcNow);
    }
}
