using ECommerce.Domain.Core.Entities;

namespace ECommerce.Domain.Core.Services;

public interface IReadOnlyService<TEntity> where TEntity : class, IEntity, new()
{
    public Task<TResponse> GetByIdAsync<TResponse>(Guid id, CancellationToken ct);
    public Task<List<TResponse>> GetPagedAsync<TResponse>(CancellationToken ct, int pageNumber = 1, int pageSize = 20);
    public IQueryable<TEntity> Query();
}
