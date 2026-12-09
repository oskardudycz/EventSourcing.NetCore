namespace Shipments.Api.Tests;

public class Time(ShipmentsApi api)
{
    public DateTimeOffset Now => api.AppClock.GetUtcNow();
}
