using System.Net.Http.Json;

namespace Core.Requests;

public interface IExternalCommandBus
{
    Task Post<T>(string url, string path, T command, CancellationToken cancellationToken = default) where T : notnull;
    Task Put<T>(string url, string path, T command, CancellationToken cancellationToken = default) where T : notnull;
    Task Delete<T>(string url, string path, T command, CancellationToken cancellationToken = default) where T : notnull;
}

public class ExternalCommandBus(IHttpClientFactory httpClientFactory): IExternalCommandBus
{
    public async Task Post<T>(string url, string path, T command, CancellationToken cancellationToken = default)
        where T : notnull
    {
        using var response = await ClientFor(url).PostAsJsonAsync(path, command, cancellationToken)
            .ConfigureAwait(false);

        response.EnsureSuccessStatusCode();
    }

    public async Task Put<T>(string url, string path, T command, CancellationToken cancellationToken = default)
        where T : notnull
    {
        using var response = await ClientFor(url).PutAsJsonAsync(path, command, cancellationToken)
            .ConfigureAwait(false);

        response.EnsureSuccessStatusCode();
    }

    public async Task Delete<T>(string url, string path, T command, CancellationToken cancellationToken = default)
        where T : notnull
    {
        using var response = await ClientFor(url).DeleteAsync(path, cancellationToken).ConfigureAwait(false);

        response.EnsureSuccessStatusCode();
    }

    private HttpClient ClientFor(string url)
    {
        var client = httpClientFactory.CreateClient();
        client.BaseAddress = new Uri(url);
        return client;
    }
}
