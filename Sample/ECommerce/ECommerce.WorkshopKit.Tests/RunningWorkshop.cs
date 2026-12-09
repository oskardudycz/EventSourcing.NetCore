using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Carts.Messaging;
using Ogooreck.API;
using Orders.Messaging;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.WorkshopKit.Tests;

public sealed class RunningWorkshop(WorkshopPorts ports)
{
    public const string ImagePrefix = "ghcr.io/oskardudycz/eventsourcing.netcore/e-commerce-";
    public const string LocalImageTag = "workshop-tests";
    public static readonly string[] Images = ["carts", "orders", "payments", "shipments", "gateway", "shopper", "eventcatalog"];

    private static readonly TimeSpan Startup = TimeSpan.FromMinutes(5);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public static async Task AwaitAnswering(Uri url)
    {
        using var deadline = new CancellationTokenSource(Startup);
        HttpStatusCode? last = null;
        while (!deadline.IsCancellationRequested)
        {
            try
            {
                using var response = await Http.GetAsync(url, deadline.Token);
                if (response.StatusCode == OK)
                    return;
                last = response.StatusCode;
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), CancellationToken.None);
        }

        throw new TimeoutException($"{url} didn't answer 200 within {Startup}, last status: {last}");
    }

    public static async Task Retrying(Func<Task> check, TimeSpan within)
    {
        using var deadline = new CancellationTokenSource(within);
        while (true)
        {
            try
            {
                await check();
                return;
            }
            catch (Exception) when (!deadline.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), CancellationToken.None);
            }
        }
    }

    public async Task<OrderId> BuysShoesAndWaitsForTheOrder()
    {
        var customerId = Guid.NewGuid();
        var orderId = OrderId.DerivedFrom(ShoppingCartId.Of(customerId, 1).Value);
        await using var shop = new ShopApi(ports.ShopUrl);

        await shop.Given(
                Post($"/customers/{customerId}/shopping-carts/current/product-items",
                    new { productId = Guid.NewGuid(), quantity = 2 }),
                Post($"/customers/{customerId}/shopping-carts/current/checkout",
                    new RequestOptions { Headers = [("If-Match", WeakETag(1))] }))
            .When(Eventually(Get($"/customers/{customerId}/orders/{orderId.Tail}")))
            .Then([ExpectResponse(OK)], TestContext.Current.CancellationToken);

        return orderId;
    }

    public Task<string> DeveloperToolsPage() =>
        Http.GetStringAsync(new Uri(ports.ShopUrl, "/developer-tools"));

    public async Task<IReadOnlyList<string>> KafkaTopics() =>
        Names((await GetJson(new Uri(ports.KafbatUIUrl, "/api/clusters/e-commerce/topics?perPage=100")))["topics"]!.AsArray());

    public async Task<IReadOnlyList<string>> RabbitMQQueues()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(ports.RabbitMQManagementUrl, "/api/queues"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String("guest:guest"u8.ToArray()));
        using var response = await Http.SendAsync(request);
        return Names(JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsArray());
    }

    public async Task<IReadOnlyList<string>> SavedQueries() =>
        (await GetJson(new Uri(ports.PgwebUrl, "/api/local_queries"))).AsArray()
        .Select(query => query!["id"]!.GetValue<string>())
        .ToList();

    public Task<JsonNode> RunSavedQuery(string id) =>
        PostForm(new Uri(ports.PgwebUrl, $"/api/local_queries/{id}"), []);

    public Task<JsonNode> RunQuery(string sql) =>
        PostForm(new Uri(ports.PgwebUrl, "/api/query"), [new("query", sql)]);

    public static async Task RemoveLocalImages()
    {
        foreach (var image in Images)
        {
            var start = new ProcessStartInfo("docker", ["image", "rm", "--force", $"{ImagePrefix}{image}:{LocalImageTag}"])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var removal = Process.Start(start)!;
            await removal.WaitForExitAsync();
        }
    }

    private static List<string> Names(JsonArray items) =>
        items.Select(item => item!["name"]!.GetValue<string>()).ToList();

    private static async Task<JsonNode> GetJson(Uri url) =>
        JsonNode.Parse(await Http.GetStringAsync(url))!;

    private static async Task<JsonNode> PostForm(Uri url, KeyValuePair<string, string>[] form)
    {
        using var response = await Http.PostAsync(url, new FormUrlEncodedContent(form));
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }
}

public sealed class ShopApi(Uri shop): ApiSpecification(() => Task.FromResult(shop), spec => spec);
