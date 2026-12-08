using Carts.Api.CurrentShoppingCarts;
using Carts.Api.Tests.CurrentShoppingCarts;
using Carts.Pricing;
using Core.Testing;
using Core.Testing.Messaging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Ogooreck.Marten;
using Xunit;

namespace Carts.Api.Tests;

public class ShoppingCartsApplicationFactory: TestWebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services
                .AddSingleton<IProductPriceCalculator, ChangeablePrices>()
                .AddSingleton(Time.Clock)
                .AddSingleton(new LongPollingDeadline(TimeSpan.FromMilliseconds(50))));
    }
}

public static class EventStore
{
    public static readonly MartenPlugin Marten = new();
}

public class ApiFixture: IDisposable
{
    public ApiFixture() =>
        API = ApiSpecification.For<Program>(_ => new ShoppingCartsApplicationFactory())
            .Use(EventStore.Marten)
            .Use(InMemoryBusPlugin.PublishingThroughTheBus());

    public ApiSpecification<Program> API { get; }

    public void Dispose() => API.Dispose();
}

[CollectionDefinition("ApiTests")]
public class DatabaseCollection: ICollectionFixture<ApiFixture>;

[Collection("ApiTests")]
public abstract class ApiTest(ApiFixture fixture)
{
    protected readonly ApiSpecification<Program> API = fixture.API;
}
