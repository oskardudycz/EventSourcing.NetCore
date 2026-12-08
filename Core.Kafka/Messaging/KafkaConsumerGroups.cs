using Core.Messaging;

namespace Core.Kafka.Messaging;

public record KafkaConsumerGroups(IReadOnlyList<MessageQueue> Queues);
