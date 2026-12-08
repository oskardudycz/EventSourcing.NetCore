using Carts.CurrentCart;
using Carts.CurrentShoppingCarts;
using Carts.External;
using Carts.GettingCart;
using Carts.Messaging;
using Carts.Pricing;
using Core.Marten;
using Core.Marten.Commands;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Carts;

public static class Config
{
    public static IServiceCollection AddCartsModule(this IServiceCollection services, IConfiguration config) =>
        services
            .AddMarten(config, options =>
            {
                options.Projections.DaemonLockId = 222222;
                options.ConfigureShoppingCarts();
                options.DisableNpgsqlLogging = true;
                options.Events.StreamIdentity = StreamIdentity.AsString;
            }).UseNpgsqlDataSource()
            .AddSubscriptionWithServices<ShoppingCartsExternalSubscription>(
                ServiceLifetime.Singleton,
                options =>
                {
                    options.Name = "shopping-carts-external";
                    options.IncludeType<ShoppingCartEvent.ShoppingCartCheckedOut>();
                }
            )
            .Services
            .AddShoppingCarts();

    private static void ConfigureShoppingCarts(this StoreOptions options)
    {
        options.Schema.For<Cart>().Identity(cart => cart.ShoppingCartId)
            .Metadata(metadata => metadata.Revision.MapTo(cart => cart.Version));
        options.Schema.For<CustomerShoppingCart>().Identity(cart => cart.ShoppingCartId);
        options.Schema.For<ShoppingCartSummary>().Identity(summary => summary.ShoppingCartId);

        options.Projections.Add<CartProjection>(ProjectionLifecycle.Inline);
        options.Projections.Add<CustomerShoppingCartProjection>(ProjectionLifecycle.Inline);
        options.Projections.Add<ShoppingCartSummaryProjection>(ProjectionLifecycle.Live);
    }

    private static IServiceCollection AddShoppingCarts(this IServiceCollection services) =>
        services
            .AddSingleton<IProductPriceCalculator, RandomProductPriceCalculator>()
            .AddSingleton<CustomerShoppingCarts>()
            .AddSingleton(sp => new CommandHandler<string, ShoppingCart, ShoppingCartEvent>(
                sp.GetRequiredService<ISessionFactory>(),
                shoppingCartId => shoppingCartId,
                ShoppingCart.Initial,
                ShoppingCart.Evolve
            ))
            .AddSingleton<ShoppingCartFacade>()
            .AddShoppingCartsMessaging()
            .AddSingleton<ShoppingCartExternalEventForwarder>();
}
