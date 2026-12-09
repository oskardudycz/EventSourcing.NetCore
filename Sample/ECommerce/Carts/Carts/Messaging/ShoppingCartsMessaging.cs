using Core.Ids;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Carts.Messaging;

public static class ShoppingCartsMessaging
{
    public const string External = "shopping_carts-external";
    public const string ShoppingCartCheckedOutTypeName = "shopping_carts.shopping_cart_checked_out:v1";

    public static IServiceCollection AddShoppingCartsMessaging(this IServiceCollection services) =>
        services
            .AddSingleton(new MessageMapping().Register<ShoppingCartCheckedOut>(ShoppingCartCheckedOutTypeName))
            .AddSingleton(new MessageChannel(External))
            .AddSingleton(new MessageRoutes()
                .Route<ShoppingCartCheckedOut>(checkedOut =>
                    new RoutingTarget(External, Urns.RoutingKeyOf(checkedOut.CartId))));
}
