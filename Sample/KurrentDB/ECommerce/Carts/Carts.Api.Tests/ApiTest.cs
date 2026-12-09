using Carts.Pricing;
using Carts.ShoppingCarts.Products;
using Core.KurrentDB;
using Core.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Xunit;

namespace Carts.Api.Tests;

public class ShoppingCartsApplicationFactory: TestWebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services
            .AddSingleton<IProductPriceCalculator, FixedProductPriceCalculator>()
            .AddSingleton(new KurrentDBStreams($"test{Guid.CreateVersion7():N}_")));
    }

    private sealed class FixedProductPriceCalculator: IProductPriceCalculator
    {
        public IReadOnlyList<PricedProductItem> Calculate(params ProductItem[] productItems) =>
            productItems.Select(item => new PricedProductItem(item, ApiFixture.UnitPrice)).ToArray();
    }
}

public class ApiFixture: IDisposable
{
    public const decimal UnitPrice = 13m;

    public ApiSpecification<Program> API { get; } =
        ApiSpecification.For<Program>(_ => new ShoppingCartsApplicationFactory());

    public void Dispose() => API.Dispose();
}

[CollectionDefinition("ApiTests")]
public class DatabaseCollection: ICollectionFixture<ApiFixture>;

[Collection("ApiTests")]
public abstract class ApiTest(ApiFixture fixture)
{
    protected readonly ApiSpecification<Program> API = fixture.API;
}
