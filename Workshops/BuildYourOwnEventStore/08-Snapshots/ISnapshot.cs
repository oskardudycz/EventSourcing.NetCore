namespace EventStoreBasics;

public interface ISnapshot
{
    public Type Handles { get; }
    public void Handle(IAggregate aggregate);
}
