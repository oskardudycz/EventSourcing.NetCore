using ECommerce.Domain.Products.GettingById;
using ECommerce.Domain.Products.GettingProducts;

using static ECommerce.Domain.Products.GettingById.GetProductByIdHandler;
using static ECommerce.Domain.Products.GettingProducts.GetProductsHandler;

namespace ECommerce.Domain.Products;

public class ProductReadOnlyService(IQueryable<Product> products)
{
    public Task<ProductDetailsResponse?> GetByIdAsync(GetProductById query, CancellationToken ct) =>
        products.HandleAsync(query, ct);

    public Task<List<ProductShortInfoResponse>> GetPagedAsync(
        GetProducts query,
        CancellationToken ct
    ) =>
        products.HandleAsync(query, ct);
}
