extern alias orders;
using Core.Events;
using JasperFx.Events;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Ogooreck.Marten;
using PaymentAuthorized = Orders.Messaging.PaymentAuthorized;
using PaymentsClient = orders::Orders.Api.Payments.PaymentsClient;

namespace ECommerce.Tests;

public sealed class OrdersApi: ApiSpecification<orders::Program>
{
    private readonly AppServices appServices;

    public OrdersApi(ShopApps shop) : this(shop, new AppServices(), new MartenPlugin())
    {
    }

    private OrdersApi(ShopApps shop, AppServices appServices, MartenPlugin marten) : base(
        _ => new OrdersApplicationFactory(shop), spec => shop.Plugged(spec, "orders", marten).Use(appServices))
    {
        this.appServices = appServices;
        Appended = marten.Appended;
    }

    public Recorded<IEvent> Appended { get; }

    public IServiceProvider Services => appServices.Services;

    public HttpMessageHandler Handler() => appServices.Handler();
}

public sealed class OrdersApplicationFactory(ShopApps shop): ShopAppFactory<orders::Program>(shop)
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddHttpClient<PaymentsClient>().ConfigurePrimaryHttpMessageHandler(Shop.Payments.Handler);
            services.AddEventHandler<PaymentAuthorized>((reply, _) =>
            {
                Shop.PaymentRepliesReadByOrders.Enqueue(reply.ReferenceId);
                return Task.CompletedTask;
            });
            var readingFirst = services[^1];
            services.RemoveAt(services.Count - 1);
            services.Insert(0, readingFirst);
        });
    }
}
