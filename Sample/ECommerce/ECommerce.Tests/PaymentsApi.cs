extern alias payments;
using JasperFx.Events;
using Ogooreck.API;
using Ogooreck.Marten;

namespace ECommerce.Tests;

public sealed class PaymentsApi: ApiSpecification<payments::Program>
{
    private readonly AppServices appServices;

    public PaymentsApi(ShopApps shop) : this(shop, new AppServices(), new MartenPlugin())
    {
    }

    private PaymentsApi(ShopApps shop, AppServices appServices, MartenPlugin marten) : base(
        _ => new ShopAppFactory<payments::Program>(shop), spec => shop.Plugged(spec, "payments", marten).Use(appServices))
    {
        this.appServices = appServices;
        Appended = marten.Appended;
    }

    public Recorded<IEvent> Appended { get; }

    public IServiceProvider Services => appServices.Services;

    public HttpMessageHandler Handler() => appServices.Handler();
}
