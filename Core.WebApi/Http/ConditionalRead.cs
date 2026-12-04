using Core.Projections;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace Core.WebApi.Http;

public static class ConditionalRead
{
    public static async Task<IResult> NewerThan<TDocument>(
        HttpResponse response,
        string? ifNoneMatch,
        Func<CancellationToken, Task<TDocument?>> find,
        Func<TDocument, long> versionOf,
        Func<Exception> whenMissing,
        TimeSpan deadline,
        CancellationToken ct
    ) where TDocument : class
    {
        var seen = VersionIn(ifNoneMatch);
        var document = await LongPolling.RetryUntil(find, found => versionOf(found) > seen, deadline, ct)
                           .ConfigureAwait(false)
                       ?? throw whenMissing();

        response.Headers.ETag = ETagOf(versionOf(document));

        if (versionOf(document) <= seen)
            return Results.StatusCode(StatusCodes.Status304NotModified);

        return Results.Ok(document);
    }

    public static string ETagOf(long version) =>
        new EntityTagHeaderValue($"\"{version}\"", true).ToString();

    private static long VersionIn(string? ifNoneMatch)
    {
        if (ifNoneMatch == null || !EntityTagHeaderValue.TryParseList([ifNoneMatch], out var eTags))
            return long.MinValue;

        return eTags.Select(eTag => long.Parse(eTag.Tag.AsSpan().Trim('"'))).DefaultIfEmpty(long.MinValue).Max();
    }
}
