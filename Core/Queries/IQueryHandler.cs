namespace Core.Queries;

public interface IQueryHandler<in TQuery, TResponse>
    where TQuery : notnull
{
    public Task<TResponse> Handle(TQuery request, CancellationToken cancellationToken);
}
