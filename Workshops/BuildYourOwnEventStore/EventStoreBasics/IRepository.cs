namespace EventStoreBasics;

public interface IRepository<T> where T : IAggregate
{
    public Task<T?> Find(Guid id, CancellationToken ct = default);

    public Task Add(T aggregate, CancellationToken ct = default);

    public Task Update(T aggregate, CancellationToken ct = default);

    public Task Delete(T aggregate, CancellationToken ct = default);
}
