using ECommerce.Domain.Core.Requests;

namespace ECommerce.Domain.Core.Services;

public interface IService
{
    public Task CreateAsync<TCreateRequest>(TCreateRequest request, CancellationToken ct);

    public Task UpdateAsync<TUpdateRequest>(TUpdateRequest request, CancellationToken ct)
        where TUpdateRequest : IUpdateRequest;

    public Task DeleteByIdAsync(Guid id, CancellationToken ct);
}
