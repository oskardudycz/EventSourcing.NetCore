extern alias shipments;
using Ogooreck.API;

namespace ECommerce.Tests;

public sealed class ShipmentsApi: ApiSpecification<shipments::Program>
{
    private readonly AppServices appServices;

    public ShipmentsApi(ShopApps shop) : this(shop, new AppServices())
    {
    }

    private ShipmentsApi(ShopApps shop, AppServices appServices) : base(
        _ => new ShopAppFactory<shipments::Program>(shop), spec => shop.Plugged(spec, "shipments").Use(appServices)) =>
        this.appServices = appServices;

    public IServiceProvider Services => appServices.Services;

    public HttpMessageHandler Handler() => appServices.Handler();
}
