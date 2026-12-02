using ApplicationLogic.KurrentDB.Core.KurrentDB;
using ApplicationLogic.KurrentDB.Mixed.Pricing;
using Core.Validation;
using KurrentDB.Client;
using Microsoft.AspNetCore.Mvc;
using static System.DateTimeOffset;
using static Microsoft.AspNetCore.Http.TypedResults;

namespace ApplicationLogic.KurrentDB.Mixed.ShoppingCarts;

public static class Api
{
    public static WebApplication ConfigureMixedShoppingCarts(this WebApplication app)
    {
        var clients = app.MapGroup("/api/mixed/clients/{clientId:guid}/");
        var shoppingCarts = clients.MapGroup("shopping-carts");
        var shoppingCart = shoppingCarts.MapGroup("{shoppingCartId:guid}");
        var productItems = shoppingCart.MapGroup("product-items");

        shoppingCarts.MapPost("",
            async (KurrentDBClient eventStore,
                Guid clientId,
                CancellationToken ct) =>
            {
                var shoppingCartId = Uuid.NewUuid().ToGuid();

                await eventStore.Add<ShoppingCart>(shoppingCartId,
                    [ShoppingCart.Open(shoppingCartId, clientId.NotEmpty(), Now).Item1], ct);

                return Created($"/api/mixed/clients/{clientId}/shopping-carts/{shoppingCartId}", shoppingCartId);
            }
        );

        productItems.MapPost("",
            async (
                IProductPriceCalculator pricingCalculator,
                KurrentDBClient eventStore,
                Guid shoppingCartId,
                AddProductRequest body,
                CancellationToken ct) =>
            {
                var productItem = body.ProductItem.NotNull().ToProductItem();

                await eventStore.GetAndUpdate(shoppingCartId,
                    state => [state.AddProduct(pricingCalculator, productItem, Now)], ct);

                return NoContent();
            }
        );

        productItems.MapDelete("{productId:guid}",
            async (
                KurrentDBClient eventStore,
                Guid shoppingCartId,
                [FromRoute] Guid productId,
                [FromQuery] int? quantity,
                [FromQuery] decimal? unitPrice,
                CancellationToken ct) =>
            {
                var productItem = new PricedProductItem
                {
                    ProductId = productId.NotEmpty(),
                    Quantity = quantity.NotNull().Positive(),
                    UnitPrice = unitPrice.NotNull().Positive()
                };

                await eventStore.GetAndUpdate(shoppingCartId,
                    state => [state.RemoveProduct(productItem, Now)],
                    ct);

                return NoContent();
            }
        );

        shoppingCart.MapPost("confirm",
            async (KurrentDBClient eventStore,
                Guid shoppingCartId,
                CancellationToken ct) =>
            {
                await eventStore.GetAndUpdate(shoppingCartId,
                    state => [state.Confirm(Now)], ct);

                return NoContent();
            }
        );

        shoppingCart.MapDelete("",
            async (KurrentDBClient eventStore,
                Guid shoppingCartId,
                CancellationToken ct) =>
            {
                await eventStore.GetAndUpdate(shoppingCartId,
                    state => [state.Cancel(Now)], ct);

                return NoContent();
            }
        );

        shoppingCart.MapGet("",
            async Task<IResult> (
                KurrentDBClient eventStore,
                Guid shoppingCartId,
                CancellationToken ct) =>
            {
                var result = await eventStore.GetShoppingCart(shoppingCartId, ct);

                return result is not null ? Ok(result) : NotFound();
            }
        );

        return app;
    }
}

public record ProductItemRequest(
    Guid? ProductId,
    int? Quantity
)
{
    public ProductItem ToProductItem() => new() { ProductId = ProductId.NotEmpty(), Quantity = Quantity.NotNull().Positive() };
}

public record AddProductRequest(
    ProductItemRequest? ProductItem
);
