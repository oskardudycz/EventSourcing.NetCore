using System.Collections;

namespace EventStoreBasics;

public interface IEventStore
{
    public Task Init(CancellationToken ct = default);

    public void AddSnapshot(ISnapshot snapshot);

    public void AddProjection(IProjection projection);

    public Task<bool> AppendEvent<TStream>(Guid streamId, object @event, long? expectedVersion = null, CancellationToken ct = default) where TStream : notnull;

    public Task<T?> AggregateStream<T>(Guid streamId, long? atStreamVersion = null, DateTime? atTimestamp = null, CancellationToken ct = default) where T : notnull;

    public Task<StreamState?> GetStreamState(Guid streamId, CancellationToken ct = default);

    public Task<IEnumerable> GetEvents(Guid streamId, long? atStreamVersion = null, DateTime? atTimestamp = null, CancellationToken ct = default);

    public Task<bool> Store<TStream>(TStream aggregate, CancellationToken ct = default) where TStream : IAggregate;
}
