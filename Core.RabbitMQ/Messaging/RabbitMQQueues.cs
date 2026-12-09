namespace Core.RabbitMQ.Messaging;

public record RabbitMQQueue(string Name, string BoundTo, string Pattern);

public class RabbitMQQueues
{
    private readonly List<RabbitMQQueue> queues = [];

    public IReadOnlyList<RabbitMQQueue> All => queues;

    public RabbitMQQueues Queue(string name, string boundTo, string pattern = "#")
    {
        queues.Add(new RabbitMQQueue(name, boundTo, pattern));
        return this;
    }
}
