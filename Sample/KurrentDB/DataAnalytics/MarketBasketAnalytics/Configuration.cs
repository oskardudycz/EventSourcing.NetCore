using Core.Messaging;
using MarketBasketAnalytics.CartAbandonmentRateAnalysis;
using MarketBasketAnalytics.Carts;
using MarketBasketAnalytics.MarketBasketAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MarketBasketAnalytics;

public static class Configuration
{
    public static IServiceCollection AddMarketBasketAnalytics(this IServiceCollection services, IConfiguration configuration) =>
        services
            .AddSingleton(new MessageMapping().Trust(
                typeof(ShoppingCartConfirmed).Namespace!,
                typeof(CartAbandonmentRateCalculated).Namespace!,
                typeof(CartProductItemsMatched).Namespace!
            ))
            .AddCartAbandonmentRateAnalysis()
            .AddMarketBasketAnalysis();
}
