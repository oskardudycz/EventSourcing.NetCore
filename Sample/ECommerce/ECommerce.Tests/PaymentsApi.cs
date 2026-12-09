extern alias payments;
using Ogooreck.API;

namespace ECommerce.Tests;

public sealed class PaymentsApi: ApiSpecification<payments::Program>
{
    private readonly AppServices appServices;

    public PaymentsApi(ShopApps shop) : this(shop, new AppServices())
    {
    }

    private PaymentsApi(ShopApps shop, AppServices appServices) : base(
        _ => new ShopAppFactory<payments::Program>(shop), spec => shop.Plugged(spec, "payments").Use(appServices)) =>
        this.appServices = appServices;

    public IServiceProvider Services => appServices.Services;

    public HttpMessageHandler Handler() => appServices.Handler();
}
