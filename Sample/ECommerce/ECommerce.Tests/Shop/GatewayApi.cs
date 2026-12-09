extern alias gateway;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Ogooreck.API;
using Yarp.ReverseProxy.Forwarder;

namespace ECommerce.Tests.Shop;

public sealed class GatewayApi: ApiSpecification<gateway::Program>
{
    private readonly AppServices appServices;

    public GatewayApi(ECommerceApps apps) : this(apps, new AppServices())
    {
    }

    private GatewayApi(ECommerceApps apps, AppServices appServices) : base(
        _ => new GatewayApplicationFactory(apps), spec => spec.Use(appServices)) =>
        this.appServices = appServices;

    public HttpMessageHandler Handler() => appServices.Handler();
}

public sealed class GatewayApplicationFactory(ECommerceApps apps): WebApplicationFactory<gateway::Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IForwarderHttpClientFactory>(
                new TestServersForwarderHttpClientFactory(apps))));
}

public sealed class TestServersForwarderHttpClientFactory(ECommerceApps apps): IForwarderHttpClientFactory
{
    public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) =>
        new(HandlerOf(context.ClusterId), disposeHandler: true);

    private HttpMessageHandler HandlerOf(string clusterId) =>
        clusterId switch
        {
            "carts" => apps.Carts.Handler(),
            "orders" => apps.Orders.Handler(),
            "payments" => apps.Payments.Handler(),
            "shipments" => apps.Shipments.Handler(),
            _ => throw new ArgumentOutOfRangeException(nameof(clusterId), clusterId, "No test app for the cluster")
        };
}
