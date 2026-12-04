using System.Text.Json;
using Core.Projections;
using Core.WebApi.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace Core.Tests.Http;

public class ConditionalReadTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromMilliseconds(300);

    private readonly CancellationToken ct = TestContext.Current.CancellationToken;
    private int reads;

    [Fact]
    public async Task AReadWithoutIfNoneMatchAnswersTheDocumentWithItsETag()
    {
        var response = await Respond(
            await ConditionalRead.NewerThan(null, _ => Read(new Document(2)), () => new Missing(), Deadline, ct));

        response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        response.Headers.ETag.ToString().ShouldBe("W/\"2\"");
        BodyOf(response).ShouldBe(new Document(2));
    }

    [Fact]
    public async Task AReadWaitsUntilTheViewHasAVersionNewerThanTheOneTheClientSaw()
    {
        var response = await Respond(
            await ConditionalRead.NewerThan(
                "W/\"1\"", _ => Read(new Document(reads < 2 ? 1 : 2)), () => new Missing(), Deadline, ct));

        response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        response.Headers.ETag.ToString().ShouldBe("W/\"2\"");
        reads.ShouldBe(3);
    }

    [Fact]
    public async Task AReadAnswersNotModifiedWhenNothingNewerArrivesBeforeTheDeadline()
    {
        var response = await Respond(
            await ConditionalRead.NewerThan("W/\"2\"", _ => Read(new Document(2)), () => new Missing(), Deadline, ct));

        response.StatusCode.ShouldBe(StatusCodes.Status304NotModified);
        response.Headers.ETag.ToString().ShouldBe("W/\"2\"");
        response.Body.Length.ShouldBe(0);
    }

    [Fact]
    public Task AReadOfADocumentThatNeverAppearsFailsAsTheCallerDecides() =>
        Should.ThrowAsync<Missing>(() =>
            ConditionalRead.NewerThan(null, _ => Task.FromResult<Document?>(null), () => new Missing(), Deadline, ct));

    [Fact]
    public Task AReadWithAnyVersionInIfNoneMatchIsRejected() =>
        Should.ThrowAsync<ArgumentException>(() =>
            ConditionalRead.NewerThan("*", _ => Read(new Document(2)), () => new Missing(), Deadline, ct));

    [Fact]
    public Task AReadWithAnIfNoneMatchThatIsNotAVersionIsRejected() =>
        Should.ThrowAsync<ArgumentException>(() =>
            ConditionalRead.NewerThan("\"abc\"", _ => Read(new Document(2)), () => new Missing(), Deadline, ct));

    private Task<Document?> Read(Document document)
    {
        reads++;
        return Task.FromResult<Document?>(document);
    }

    private static async Task<HttpResponse> Respond(IResult result)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
            Response = { Body = new MemoryStream() }
        };

        await result.ExecuteAsync(context);

        return context.Response;
    }

    private static Document? BodyOf(HttpResponse response)
    {
        response.Body.Position = 0;
        return JsonSerializer.Deserialize<Document>(response.Body, JsonSerializerOptions.Web);
    }

    private record Document(long Version): IVersioned;

    private class Missing: Exception;
}
