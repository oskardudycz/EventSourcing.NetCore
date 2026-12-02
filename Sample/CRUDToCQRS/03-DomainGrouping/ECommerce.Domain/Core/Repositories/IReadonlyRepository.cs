using ECommerce.Domain.Core.Entities;

namespace ECommerce.Domain.Core.Repositories;

public interface IReadonlyRepository<TEntity> where TEntity : class, IEntity
{
    public Task<TEntity?> FindByIdAsync(Guid id, CancellationToken cancellationToken);
    public IQueryable<TEntity> Query();
}
