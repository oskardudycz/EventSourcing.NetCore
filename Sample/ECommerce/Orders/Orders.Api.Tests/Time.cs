using Microsoft.Extensions.Time.Testing;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace Orders.Api.Tests;

public class Time
{
    private static readonly FakeTimeProvider SharedClock = new();

    public static TimeProvider Clock => SharedClock;

    public DateTimeOffset Now => SharedClock.GetUtcNow();

    public TestStep Passes(TimeSpan duration) =>
        Action(_ =>
        {
            SharedClock.Advance(duration);
            return Task.CompletedTask;
        });
}
