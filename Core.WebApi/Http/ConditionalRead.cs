using Core.Projections;
using Core.WebApi.Headers;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Core.WebApi.Http;

public static class ConditionalRead
{
    private const string IfNoneMatchNeedsVersions =
        "If-None-Match must hold the versions you have seen, such as W/\"2\", from the ETag.";

    public static async Task<IResult> NewerThan<TDocument>(
        string? ifNoneMatch,
        Func<CancellationToken, Task<TDocument?>> find,
        Func<Exception> whenMissing,
        TimeSpan deadline,
        CancellationToken ct
    ) where TDocument : class, IVersioned =>
        await NewerThan(ifNoneMatch, find, _ => Task.FromResult(whenMissing()), deadline, ct).ConfigureAwait(false);

    public static async Task<IResult> NewerThan<TDocument>(
        string? ifNoneMatch,
        Func<CancellationToken, Task<TDocument?>> find,
        Func<CancellationToken, Task<Exception>> whenMissing,
        TimeSpan deadline,
        CancellationToken ct
    ) where TDocument : class, IVersioned
    {
        var seen = VersionIn(ifNoneMatch);
        var document = await LongPolling.RetryUntil(find, found => found.Version > seen, deadline, ct)
                           .ConfigureAwait(false)
                       ?? throw await whenMissing(ct).ConfigureAwait(false);

        var result = document.Version > seen
            ? Results.Ok(document)
            : Results.StatusCode(StatusCodes.Status304NotModified);

        return result.WithETag(document.Version);
    }

    private static long VersionIn(string? ifNoneMatch)
    {
        if (ifNoneMatch == null)
            return long.MinValue;

        if (!EntityTagHeaderValue.TryParseList([ifNoneMatch], out var eTags))
            throw new ArgumentException(IfNoneMatchNeedsVersions);

        return eTags
            .Select(eTag => eTag.TryGetVersion(out var version)
                ? version
                : throw new ArgumentException(IfNoneMatchNeedsVersions))
            .DefaultIfEmpty(long.MinValue)
            .Max();
    }
}
