using Core.Projections;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace Core.Tests.Projections;

public class LongPollingTests
{
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private int reads;

    [Fact]
    public async Task AViewThatHasTheDocumentAnswersAtOnce()
    {
        var found = await LongPolling.RetryIfNotFound(_ => Read("order"), TimeSpan.FromSeconds(1), ct);

        found.ShouldBe("order");
        reads.ShouldBe(1);
    }

    [Fact]
    public async Task AViewThatCatchesUpWithinTheDeadlineAnswersWithTheDocument()
    {
        var found = await LongPolling.RetryIfNotFound(_ => Read(reads < 2 ? null : "order"), TimeSpan.FromSeconds(1), ct);

        found.ShouldBe("order");
        reads.ShouldBe(3);
    }

    [Fact]
    public async Task AViewThatDoesNotCatchUpIsGivenUpOnceTheDeadlinePasses()
    {
        var time = new FakeTimeProvider();
        var startedAt = time.GetTimestamp();

        var reading = LongPolling.RetryIfNotFound(_ => Read(null), TimeSpan.FromHours(1), ct, time);
        while (!reading.IsCompleted)
        {
            time.Advance(TimeSpan.FromMinutes(1));
            await Task.Delay(1, ct);
        }

        (await reading).ShouldBeNull();
        time.GetElapsedTime(startedAt).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromHours(1));
        reads.ShouldBeGreaterThan(1);
    }

    private Task<string?> Read(string? document)
    {
        reads++;
        return Task.FromResult(document);
    }
}
