using Carts.ShoppingCarts.GettingCartById;
using Core.Exceptions;
using Core.KurrentDB.Events;
using Core.Queries;
using KurrentDB.Client;

namespace Carts.ShoppingCarts.GettingCartAtVersion;

public record GetCartAtVersion(
    Guid CartId,
    ulong Version
)
{
    public static GetCartAtVersion Create(Guid? cartId, ulong? version)
    {
        if (cartId == null || cartId == Guid.Empty)
        {
            throw new ArgumentOutOfRangeException(nameof(cartId));
        }

        if (version == null)
        {
            throw new ArgumentOutOfRangeException(nameof(version));
        }

        return new GetCartAtVersion(cartId.Value, version.Value);
    }
}

internal class HandleGetCartAtVersion(KurrentDBClient eventStore):
    IQueryHandler<GetCartAtVersion, ShoppingCartDetails>
{
    public async Task<ShoppingCartDetails> Handle(GetCartAtVersion request, CancellationToken cancellationToken)
    {
        var cart = await eventStore.AggregateStream<ShoppingCartDetails>(
            request.CartId,
            cancellationToken,
            request.Version
        ) ?? throw AggregateNotFoundException.For<ShoppingCart>(request.CartId);

        return cart;
    }
}
