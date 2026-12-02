using ECommerce.Domain.Core.Entities;

namespace ECommerce.Domain.Core.Repositories;

public interface IRepository<TEntity> where TEntity : class, IEntity
{
    public void Add(TEntity entity);
    public void Update(TEntity entity);
    public void Delete(TEntity entity);
    public ValueTask<TEntity?> FindByIdAsync(Guid id, CancellationToken cancellationToken = default);
    public Task SaveChangesAsync(CancellationToken ct);
}
