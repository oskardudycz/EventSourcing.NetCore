using System.Collections;

namespace EventStoreBasics;

public interface IEventStore
{
    public void Init();

    public bool AppendEvent<TStream>(Guid streamId, object @event, long? expectedVersion = null);

    public StreamState GetStreamState(Guid streamId);

    public IEnumerable GetEvents(Guid streamId);
}
