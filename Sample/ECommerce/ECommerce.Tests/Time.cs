using Microsoft.Extensions.Time.Testing;
using Ogooreck.API;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests;

public class Time
{
    private readonly FakeTimeProvider clock = new();

    public TimeProvider Clock => clock;

    public DateTimeOffset Now => clock.GetUtcNow();

    public TestStep Passes(TimeSpan duration) =>
        Action(_ =>
        {
            clock.Advance(duration);
            return Task.CompletedTask;
        });
}
