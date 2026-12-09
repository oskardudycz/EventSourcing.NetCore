using System.Collections.Concurrent;

namespace Orders.Api.Tests.Payments;

public class StubPayments: HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<Func<HttpResponseMessage>>> answers = new();
    private readonly ConcurrentDictionary<string, int> calls = new();

    public void Answer(string paymentTail, params Func<HttpResponseMessage>[] responses) =>
        answers[$"/payments/{paymentTail}/checkout-session"] = new ConcurrentQueue<Func<HttpResponseMessage>>(responses);

    public int CallsFor(string paymentTail) =>
        calls.GetValueOrDefault($"/payments/{paymentTail}/checkout-session");

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.AbsolutePath;
        calls.AddOrUpdate(path, 1, (_, count) => count + 1);

        var responses = answers[path];
        var respond = responses.Count > 1 && responses.TryDequeue(out var next) ? next : responses.First();

        return Task.FromResult(respond());
    }
}
