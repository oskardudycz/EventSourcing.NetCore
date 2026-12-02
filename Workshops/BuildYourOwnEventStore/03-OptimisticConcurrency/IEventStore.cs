namespace EventStoreBasics;

public interface IEventStore
{
    public void Init();

    public bool AppendEvent<TStream>(Guid streamId, object @event, long? expectedVersion = null);
}
