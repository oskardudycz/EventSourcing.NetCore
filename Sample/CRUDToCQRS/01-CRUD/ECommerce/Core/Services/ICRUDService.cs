using ECommerce.Core.Requests;

namespace ECommerce.Core.Services;

public interface ICRUDService
{
    public Task<TCreateResponse> CreateAsync<TCreateRequest, TCreateResponse>(TCreateRequest request, CancellationToken ct);
    public Task<TUpdateResponse> UpdateAsync<TUpdateRequest, TUpdateResponse>(TUpdateRequest request, CancellationToken ct)
        where TUpdateRequest : IUpdateRequest;
    public Task<bool> DeleteByIdAsync(Guid id, CancellationToken ct);
    public Task<TResponse> GetByIdAsync<TResponse>(Guid id, CancellationToken ct);
    public Task<List<TResponse>> GetPagedAsync<TResponse>(CancellationToken ct, int pageNumber = 1, int pageSize = 20);
}
