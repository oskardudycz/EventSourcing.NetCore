using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Core.RabbitMQ.Messaging;
using Core.Testing.Fixtures;
using RabbitMQ.Client;

namespace Core.RabbitMQ.Tests.Messaging;

public sealed class RabbitMQTestBroker(RabbitMQContainerFixture rabbitMQ): IAsyncDisposable
{
    public record Binding(string Source, string Destination, string RoutingKey);

    private const string VirtualHost = "%2F";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient management = ManagementClient(rabbitMQ);
    private readonly List<string> collectors = [];
    private IConnection? connection;

    public async Task<IReadOnlyList<string>> QueueNames() =>
        NamesOf(await management.GetFromJsonAsync<JsonElement>("api/queues").ConfigureAwait(false));

    public async Task<IReadOnlyList<string>> ExchangeNames() =>
        NamesOf(await management.GetFromJsonAsync<JsonElement>("api/exchanges").ConfigureAwait(false));

    public Task<JsonElement> Exchange(string name) =>
        management.GetFromJsonAsync<JsonElement>($"api/exchanges/{VirtualHost}/{Uri.EscapeDataString(name)}");

    public Task<JsonElement> Queue(string name) =>
        management.GetFromJsonAsync<JsonElement>($"api/queues/{VirtualHost}/{Uri.EscapeDataString(name)}");

    public async Task<IReadOnlyList<Binding>> BindingsOf(string queue)
    {
        var bindings = await management
            .GetFromJsonAsync<JsonElement>($"api/queues/{VirtualHost}/{Uri.EscapeDataString(queue)}/bindings")
            .ConfigureAwait(false);

        return bindings.EnumerateArray()
            .Where(binding => binding.GetProperty("source").GetString() != "")
            .Select(binding => new Binding(
                binding.GetProperty("source").GetString()!,
                binding.GetProperty("destination").GetString()!,
                binding.GetProperty("routing_key").GetString()!))
            .ToList();
    }

    public async Task DeleteContaining(string text)
    {
        foreach (var queue in (await QueueNames().ConfigureAwait(false)).Where(name => name.Contains(text)))
            await management.DeleteAsync($"api/queues/{VirtualHost}/{Uri.EscapeDataString(queue)}")
                .ConfigureAwait(false);
        foreach (var exchange in (await ExchangeNames().ConfigureAwait(false)).Where(name => name.Contains(text)))
            await management.DeleteAsync($"api/exchanges/{VirtualHost}/{Uri.EscapeDataString(exchange)}")
                .ConfigureAwait(false);
    }

    public async Task<string> CollectEverythingPublishedTo(string exchange)
    {
        var queue = $"collector-{Guid.NewGuid()}";
        await using var channel = await Channel().ConfigureAwait(false);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false).ConfigureAwait(false);
        collectors.Add(queue);
        await channel.QueueBindAsync(queue, exchange, "#").ConfigureAwait(false);

        return queue;
    }

    public async Task<IReadOnlyList<BasicGetResult>> ReceiveAll(string queue, int expectedCount)
    {
        var messages = new List<BasicGetResult>();
        await using var channel = await Channel().ConfigureAwait(false);
        using var timeout = new CancellationTokenSource(Timeout);

        while (messages.Count < expectedCount)
        {
            if (await channel.BasicGetAsync(queue, autoAck: true, timeout.Token).ConfigureAwait(false) is { } message)
                messages.Add(message);
            else
                await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token).ConfigureAwait(false);
        }

        return messages;
    }

    public async Task<uint> MessageCount(string queue)
    {
        await using var channel = await Channel().ConfigureAwait(false);

        return await channel.MessageCountAsync(queue).ConfigureAwait(false);
    }

    public async Task Send(string exchange, string routingKey, string? typeId, byte[] body)
    {
        var properties = new BasicProperties { Headers = new Dictionary<string, object?>() };
        if (typeId != null)
            properties.Headers[RabbitMQMessageBus.TypeId] = typeId;

        await using var channel = await Channel().ConfigureAwait(false);
        await channel.BasicPublishAsync(exchange, routingKey, false, properties, body).ConfigureAwait(false);
    }

    public static string? Header(BasicGetResult message, string name) =>
        message.BasicProperties.Headers?.TryGetValue(name, out var value) == true && value is byte[] bytes
            ? Encoding.UTF8.GetString(bytes)
            : null;

    public async ValueTask DisposeAsync()
    {
        if (connection != null)
        {
            await using (var channel = await connection.CreateChannelAsync().ConfigureAwait(false))
                foreach (var collector in collectors)
                    await channel.QueueDeleteAsync(collector).ConfigureAwait(false);
            await connection.DisposeAsync().ConfigureAwait(false);
        }

        management.Dispose();
    }

    private async Task<IChannel> Channel()
    {
        connection ??= await new ConnectionFactory { Uri = rabbitMQ.ConnectionString }.CreateConnectionAsync()
            .ConfigureAwait(false);

        return await connection.CreateChannelAsync().ConfigureAwait(false);
    }

    private static IReadOnlyList<string> NamesOf(JsonElement items) =>
        items.EnumerateArray().Select(item => item.GetProperty("name").GetString()!).ToList();

    private static HttpClient ManagementClient(RabbitMQContainerFixture rabbitMQ)
    {
        var client = new HttpClient { BaseAddress = rabbitMQ.ManagementUrl };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(Uri.UnescapeDataString(rabbitMQ.ConnectionString.UserInfo))));

        return client;
    }
}
