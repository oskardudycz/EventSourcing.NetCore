using Confluent.Kafka;
using Confluent.Kafka.Admin;

namespace Core.Kafka;

public static class KafkaTopics
{
    public const int Partitions = 3;
    public const short Replicas = 1;

    public static async Task Declare(Handle client, IEnumerable<string> topics, TimeSpan requestTimeout)
    {
        var names = topics.Distinct().ToList();
        if (names.Count == 0)
            return;

        using var admin = new DependentAdminClientBuilder(client).Build();

        try
        {
            await admin.CreateTopicsAsync(
                names.Select(topic =>
                    new TopicSpecification { Name = topic, NumPartitions = Partitions, ReplicationFactor = Replicas }
                ),
                new CreateTopicsOptions { RequestTimeout = requestTimeout }
            ).ConfigureAwait(false);
        }
        catch (CreateTopicsException exception)
            when (exception.Results.All(result =>
                      result.Error.Code is ErrorCode.NoError or ErrorCode.TopicAlreadyExists))
        {
        }
    }
}
