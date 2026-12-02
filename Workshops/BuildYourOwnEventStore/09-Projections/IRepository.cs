namespace EventStoreBasics;

public interface IRepository<T> where T : IAggregate
{
    public T Find(Guid id);

    public void Add(T aggregate);

    public void Update(T aggregate);

    public void Delete(T aggregate);
}
