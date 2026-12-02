using System.Collections;

namespace EventStoreBasics;

public interface IEventStore
{
    public void Init();

    public bool AppendEvent<TStream>(Guid streamId, object @event, long? expectedVersion = null) where TStream : notnull;

    public T AggregateStream<T>(Guid streamId) where T : notnull;

    public StreamState? GetStreamState(Guid streamId);

    public IEnumerable GetEvents(Guid streamId);
}
