using Carts.CurrentCart;
using Carts.Messaging;
using Carts.Pricing;
using Core.Marten.Commands;
using static Carts.Messaging.ShoppingCartCommand;

namespace Carts;

public class ShoppingCartFacade(
    CommandHandler<string, ShoppingCart, ShoppingCartEvent> commandHandler,
    CustomerShoppingCarts customerShoppingCarts,
    IProductPriceCalculator prices,
    TimeProvider timeProvider
)
{
    public static string MapToStreamId(string shoppingCartId) =>
        $"ShoppingCart-{new ShoppingCartId(shoppingCartId).Tail}";

    public async Task<long> AddProductItem(Guid customerId, ProductItem productItem, CancellationToken ct)
    {
        var shoppingCartId = await customerShoppingCarts.CurrentOf(customerId, ct)
                             ?? ShoppingCartId.Of(customerId, await customerShoppingCarts.CountOf(customerId, ct) + 1).Value;
        var command = new AddProductItemToShoppingCart(
            shoppingCartId,
            customerId,
            productItem,
            prices.Calculate(productItem).UnitPrice,
            timeProvider.GetUtcNow()
        );

        return await commandHandler.Handle(shoppingCartId, command, ShoppingCartDecider.AddProductItem, ct);
    }

    public Task<long> RemoveProductItem(RemoveProductItemFromShoppingCart request, CancellationToken ct)
    {
        var command = request with { Now = timeProvider.GetUtcNow() };

        return commandHandler.Handle(
            command.ShoppingCartId,
            command.ExpectedVersion,
            command,
            ShoppingCartDecider.RemoveProductItem,
            ct
        );
    }

    public Task<long> CheckOut(CheckOutShoppingCart request, CancellationToken ct)
    {
        var checkedOutAt = timeProvider.GetUtcNow();

        return commandHandler.Handle(
            request.ShoppingCartId,
            request.ExpectedVersion,
            request,
            (command, state) => ShoppingCartDecider.CheckOut(
                command with { CurrentUnitPrices = CurrentUnitPricesOf(state), Now = checkedOutAt },
                state
            ),
            ct
        );
    }

    public async Task<bool> IsCheckedOut(string shoppingCartId, CancellationToken ct) =>
        (await commandHandler.Get(shoppingCartId, ct)).IsCheckedOut;

    private Dictionary<Guid, double> CurrentUnitPricesOf(ShoppingCart state) =>
        state.ProductItems.Items
            .Select(item => item.ProductItem)
            .ToDictionary(item => item.ProductId, item => prices.Calculate(item).UnitPrice);
}
