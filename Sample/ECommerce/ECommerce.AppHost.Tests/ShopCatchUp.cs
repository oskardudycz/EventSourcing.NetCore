using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Confluent.Kafka;
using Npgsql;

namespace ECommerce.Tests.AppHost;

public sealed class ShopCatchUp(Func<DistributedApplication> app, string bus)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    public async Task Idle(CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow + Timeout;
        var idleInARow = 0;
        while (true)
        {
            var behind = await Behind(ct);
            idleInARow = behind.Count == 0 ? idleInARow + 1 : 0;
            if (idleInARow == 2)
                return;
            if (DateTimeOffset.UtcNow > deadline)
                throw new TimeoutException($"The shop didn't catch up in {Timeout}: {string.Join("; ", behind)}");
            await Task.Delay(PollInterval, ct);
        }
    }

    private async Task<List<string>> Behind(CancellationToken ct)
    {
        var behind = await SubscriptionsBehind(ct);
        behind.AddRange(bus == "kafka" ? await ConsumerGroupsBehind(ct) : await QueuesNotEmpty(ct));
        return behind;
    }

    private async Task<List<string>> SubscriptionsBehind(CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(await app().GetConnectionStringAsync("postgres", ct));
        await connection.OpenAsync(ct);

        var schemas = new List<string>();
        await using (var command = new NpgsqlCommand(
                         "select table_schema from information_schema.tables where table_name = 'mt_event_progression'",
                         connection))
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
                schemas.Add(reader.GetString(0));

        var behind = new List<string>();
        foreach (var schema in schemas)
        {
            await using var command = new NpgsqlCommand(
                $"""
                 select progression.name, progression.last_seq_id, events.last
                 from "{schema}".mt_event_progression progression,
                      (select coalesce(max(seq_id), 0) as last from "{schema}".mt_events) events
                 where progression.last_seq_id < events.last and progression.name not like 'HighWater%'
                 """, connection);
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                behind.Add($"{schema}.{reader.GetString(0)} at {reader.GetInt64(1)} of {reader.GetInt64(2)}");
        }

        return behind;
    }

    private async Task<List<string>> ConsumerGroupsBehind(CancellationToken ct)
    {
        var bootstrapServers = await app().GetConnectionStringAsync("kafka", ct);
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = bootstrapServers }).Build();
        using var consumer = new ConsumerBuilder<Ignore, Ignore>(
            new ConsumerConfig { BootstrapServers = bootstrapServers, GroupId = "shop-catch-up" }).Build();

        var groups = await admin.ListConsumerGroupsAsync();
        var behind = new List<string>();
        foreach (var group in groups.Valid)
        {
            var offsets = await admin.ListConsumerGroupOffsetsAsync([new ConsumerGroupTopicPartitions(group.GroupId, null)]);
            foreach (var committed in offsets.SelectMany(result => result.Partitions))
            {
                var end = consumer.QueryWatermarkOffsets(committed.TopicPartition, TimeSpan.FromSeconds(5)).High;
                var position = committed.Offset == Offset.Unset ? 0 : committed.Offset.Value;
                if (position < end)
                    behind.Add($"{group.GroupId} on {committed.TopicPartition} at {position} of {end.Value}");
            }
        }

        return behind;
    }

    private async Task<List<string>> QueuesNotEmpty(CancellationToken ct)
    {
        using var http = new HttpClient();
        http.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes("guest:guest")));
        var management = app().GetEndpoint("rabbitmq", "management");
        var queues = await http.GetFromJsonAsync<JsonArray>(new Uri(management, "/api/queues"), ct) ?? [];

        return queues
            .Select(queue => (Name: queue!["name"]!.GetValue<string>(), Messages: queue["messages"]?.GetValue<long>() ?? 0))
            .Where(queue => !queue.Name.EndsWith("-dlq") && queue.Messages > 0)
            .Select(queue => $"{queue.Name} has {queue.Messages} messages")
            .ToList();
    }
}
