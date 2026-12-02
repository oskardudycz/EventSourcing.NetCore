using ECommerce.Core.Entities;

namespace ECommerce.Core.Repositories;

public interface ICRUDRepository<TEntity> where TEntity : class, IEntity
{
    public TEntity Add(TEntity entity);
    public TEntity Update(TEntity entity);
    public TEntity Delete(TEntity entity);
    public ValueTask<TEntity?> FindByIdAsync(Guid id, CancellationToken ct);
    public Task SaveChangesAsync(CancellationToken ct);
    public IQueryable<TEntity> Query();
}
