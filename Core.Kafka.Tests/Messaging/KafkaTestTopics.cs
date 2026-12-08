using System.Text;
using Confluent.Kafka;

namespace Core.Kafka.Tests.Messaging;

public static class KafkaTestTopics
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public static string[] NamesContaining(string bootstrapServers, string text)
    {
        using var admin = Admin(bootstrapServers);

        return admin.GetMetadata(Timeout).Topics
            .Select(topic => topic.Topic)
            .Where(topic => topic.Contains(text))
            .ToArray();
    }

    public static async Task DeleteContaining(string bootstrapServers, string text)
    {
        var names = NamesContaining(bootstrapServers, text);
        if (names.Length == 0)
            return;

        using var admin = Admin(bootstrapServers);
        await admin.DeleteTopicsAsync(names);
    }

    public static IReadOnlyList<ConsumeResult<string, byte[]>> RecordsOf(string bootstrapServers, string topic)
    {
        using var admin = Admin(bootstrapServers);
        var partitions = admin.GetMetadata(topic, Timeout).Topics.Single().Partitions
            .Select(partition => new TopicPartition(topic, partition.PartitionId))
            .ToList();
        using var consumer = new ConsumerBuilder<string, byte[]>(new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId = $"records-{Guid.NewGuid():N}",
            EnableAutoCommit = false
        }).Build();

        var records = new List<ConsumeResult<string, byte[]>>();
        foreach (var partition in partitions)
        {
            var offsets = consumer.QueryWatermarkOffsets(partition, Timeout);
            if (offsets.High <= offsets.Low)
                continue;

            consumer.Assign(new TopicPartitionOffset(partition, offsets.Low));
            while (records.Count(record => record.TopicPartition == partition) < offsets.High - offsets.Low)
                records.Add(consumer.Consume(Timeout) ?? throw new TimeoutException($"No record of {partition}"));
        }

        return records;
    }

    public static string? Header(ConsumeResult<string, byte[]> record, string name) =>
        record.Message.Headers.TryGetLastBytes(name, out var value) ? Encoding.UTF8.GetString(value) : null;

    private static IAdminClient Admin(string bootstrapServers) =>
        new AdminClientBuilder(new AdminClientConfig { BootstrapServers = bootstrapServers }).Build();
}
