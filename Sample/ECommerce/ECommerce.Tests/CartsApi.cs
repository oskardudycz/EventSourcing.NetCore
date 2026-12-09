extern alias carts;
using Carts.Messaging;
using Carts.Pricing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;

namespace ECommerce.Tests;

public sealed class CartsApi: ApiSpecification<carts::Program>
{
    private readonly AppServices appServices;

    public CartsApi(ShopApps shop) : this(shop, new AppServices())
    {
    }

    private CartsApi(ShopApps shop, AppServices appServices) : base(
        _ => new CartsApplicationFactory(shop), spec => shop.Plugged(spec, "carts").Use(appServices)) =>
        this.appServices = appServices;

    public IServiceProvider Services => appServices.Services;

    public HttpMessageHandler Handler() => appServices.Handler();
}

public sealed class CartsApplicationFactory(ShopApps shop): ShopAppFactory<carts::Program>(shop)
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        foreach (var (name, _) in WorkshopApps())
            builder.UseSetting($"Workshop:Apps:{name}", $"http://{name}");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IProductPriceCalculator, DefaultPrices>();
            foreach (var (name, handler) in WorkshopApps())
                services.AddHttpClient($"workshop-{name}").ConfigurePrimaryHttpMessageHandler(handler);
        });
    }

    private IEnumerable<(string Name, Func<HttpMessageHandler> Handler)> WorkshopApps()
    {
        yield return ("carts", Shop.Carts.Handler);
        yield return ("orders", Shop.Orders.Handler);
        yield return ("payments", Shop.Payments.Handler);
        yield return ("shipments", Shop.Shipments.Handler);
    }
}

public sealed class DefaultPrices: IProductPriceCalculator
{
    public const double UnitPrice = 100;

    public PricedProductItem Calculate(ProductItem productItem) => new(productItem, UnitPrice);
}
