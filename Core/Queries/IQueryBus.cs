namespace Core.Queries;

public interface IQueryBus
{
    public Task<TResponse> Query<TQuery, TResponse>(TQuery query, CancellationToken ct = default)
        where TQuery : notnull;
}
