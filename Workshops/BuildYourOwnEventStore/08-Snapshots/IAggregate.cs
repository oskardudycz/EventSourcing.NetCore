namespace EventStoreBasics;

public interface IAggregate
{
    public Guid Id { get; }
    public int Version { get; }
    public IEnumerable<object> DequeueUncommittedEvents();
}
