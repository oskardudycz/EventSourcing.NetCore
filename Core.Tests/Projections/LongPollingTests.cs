using System.Diagnostics;
using Core.Projections;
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
    public async Task AViewThatDoesNotCatchUpIsGivenUpOnAtTheDeadline()
    {
        var startedAt = Stopwatch.GetTimestamp();

        var found = await LongPolling.RetryIfNotFound(_ => Read(null), TimeSpan.FromMilliseconds(500), ct);

        var waited = Stopwatch.GetElapsedTime(startedAt);
        found.ShouldBeNull();
        waited.ShouldBeInRange(TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(700));
        reads.ShouldBeGreaterThan(1);
    }

    private Task<string?> Read(string? document)
    {
        reads++;
        return Task.FromResult(document);
    }
}
