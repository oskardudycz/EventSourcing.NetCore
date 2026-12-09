using System.Net;
using ECommerce.Workshop;

namespace Carts.Api.Workshop;

public class WorkshopApps(IHttpClientFactory clients, IConfiguration configuration)
{
    public static readonly string[] Names = ["carts", "orders", "payments", "shipments"];

    public static IServiceCollection AddWorkshopApps(IServiceCollection services, IConfiguration configuration)
    {
        foreach (var name in Names)
            services.AddHttpClient(ClientOf(name), client =>
                client.BaseAddress = configuration.GetValue<Uri>($"Workshop:Apps:{name}"));

        return services.AddSingleton<WorkshopApps>();
    }

    public async Task<IReadOnlyList<WorkshopState>> States(Guid? customerId, CancellationToken ct)
    {
        var query = customerId is { } customer ? $"?customerId={customer}" : "";

        var states = await Task.WhenAll(Configured().Select(client =>
            client.GetFromJsonAsync<WorkshopState>($"/workshop/state{query}", ct))).ConfigureAwait(false);

        return states.OfType<WorkshopState>().ToList();
    }

    public async Task<bool> PostToEach(string path, bool on, CancellationToken ct)
    {
        var answers = await Task.WhenAll(Configured().Select(client =>
            client.PostAsync($"{path}?on={on.ToString().ToLowerInvariant()}", null, ct))).ConfigureAwait(false);

        foreach (var answer in answers.Where(answer => answer.StatusCode != HttpStatusCode.NotFound))
            answer.EnsureSuccessStatusCode();

        return answers.Any(answer => answer.IsSuccessStatusCode);
    }

    private IEnumerable<HttpClient> Configured() =>
        Names.Where(name => configuration[$"Workshop:Apps:{name}"] != null)
            .Select(name => clients.CreateClient(ClientOf(name)));

    private static string ClientOf(string name) => $"workshop-{name}";
}
