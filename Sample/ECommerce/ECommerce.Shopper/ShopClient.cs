using System.Net.Http.Headers;

namespace ECommerce.Shopper;

public class ShopClient(HttpClient http, TimeProvider clock)
{
    public record Answer(int Status, string? Location, string? ETag, string Body);

    private long lastAnswerAt = DateTimeOffset.MinValue.UtcTicks;

    public Task<Answer> Get(string path, CancellationToken ct) =>
        Send(new HttpRequestMessage(HttpMethod.Get, path), ct);

    public Task<Answer> PostForm(string path, IReadOnlyDictionary<string, string> form, CancellationToken ct) =>
        Send(new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(form) }, ct);

    public Task<Answer> PostJson(string path, string json, CancellationToken ct) =>
        Send(new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new StringContent(json, new MediaTypeHeaderValue("application/json"))
        }, ct);

    public Task<Answer> Post(string path, IReadOnlyDictionary<string, string> headers, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        foreach (var (name, value) in headers)
            request.Headers.TryAddWithoutValidation(name, value);

        return Send(request, ct);
    }

    public bool AnsweredSince(DateTimeOffset moment) =>
        new DateTimeOffset(Interlocked.Read(ref lastAnswerAt), TimeSpan.Zero) >= moment;

    private async Task<Answer> Send(HttpRequestMessage request, CancellationToken ct)
    {
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        Interlocked.Exchange(ref lastAnswerAt, clock.GetUtcNow().UtcTicks);

        return new Answer(
            (int)response.StatusCode,
            response.Headers.Location?.OriginalString,
            response.Headers.ETag?.ToString(),
            await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
    }
}
