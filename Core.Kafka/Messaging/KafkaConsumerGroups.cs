namespace Core.Kafka.Messaging;

public record KafkaConsumerGroup(string Name, string Topic, string Keys);

public class KafkaConsumerGroups
{
    private readonly List<KafkaConsumerGroup> groups = [];

    public IReadOnlyList<KafkaConsumerGroup> All => groups;

    public KafkaConsumerGroups ConsumerGroup(string name, string topic, string keys = "#")
    {
        groups.Add(new KafkaConsumerGroup(name, topic, keys));
        return this;
    }
}
