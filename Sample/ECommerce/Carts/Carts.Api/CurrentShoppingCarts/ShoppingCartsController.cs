using System.Globalization;
using Carts.CurrentCart;
using Carts.CurrentShoppingCarts;
using Carts.Messaging;
using Carts.Pricing;
using JasperFx;
using Marten;
using Microsoft.AspNetCore.Mvc;
using static Carts.Messaging.ShoppingCartCommand;

namespace Carts.Api.CurrentShoppingCarts;

[ApiExplorerSettings(IgnoreApi = true)]
[Route("shop")]
public class ShoppingCartsController(
    ShoppingCartFacade shoppingCarts,
    CustomerShoppingCarts customerShoppingCarts,
    IQuerySession carts,
    IProductPriceCalculator prices
): Controller
{
    private const string CartHasChanged = "Your cart has changed. Check it and try again.";

    public record ProductOffer(DemoProducts.Product Product, double UnitPrice);

    public record ProductsPage(Guid CustomerId, int CartSize, IReadOnlyList<ProductOffer> Offers);

    public record CartPage(Guid CustomerId, Cart? Cart, IReadOnlyDictionary<Guid, string> ProductNames);

    [HttpGet("customers/{customerId:guid}/products")]
    public async Task<IActionResult> ShowProducts(Guid customerId, CancellationToken ct)
    {
        var cart = await CartOf(customerId, ct);

        return View("Products", new ProductsPage(
            customerId,
            cart?.Lines.Count ?? 0,
            DemoProducts.All()
                .Select(product => new ProductOffer(
                    product,
                    prices.Calculate(new ProductItem(product.Id, 1)).UnitPrice))
                .ToList()));
    }

    [HttpPost("customers/{customerId:guid}/cart/items")]
    public async Task<IActionResult> AddToCart(
        Guid customerId,
        [FromForm] Guid productId,
        [FromForm] int quantity,
        CancellationToken ct
    )
    {
        await shoppingCarts.AddProductItem(customerId, new ProductItem(productId, quantity), ct);

        return Redirect($"/shop/customers/{customerId}/cart");
    }

    [HttpGet("customers/{customerId:guid}/cart")]
    public async Task<IActionResult> ShowCart(Guid customerId, CancellationToken ct)
    {
        var cart = await CartOf(customerId, ct);

        return View("Cart", new CartPage(
            customerId,
            cart is { Lines.Count: > 0 } ? cart : null,
            DemoProducts.Names()));
    }

    [HttpPost("customers/{customerId:guid}/cart/items/{productId:guid}/remove")]
    public async Task<IActionResult> RemoveFromCart(
        Guid customerId,
        Guid productId,
        [FromForm] int quantity,
        [FromForm] long version,
        CancellationToken ct
    )
    {
        if (await customerShoppingCarts.CurrentOf(customerId, ct) is { } cartId)
        {
            try
            {
                await shoppingCarts.RemoveProductItem(
                    new RemoveProductItemFromShoppingCart(cartId, new ProductItem(productId, quantity), version, null),
                    ct);
            }
            catch (Exception failed) when (failed is ConcurrencyException or InvalidOperationException)
            {
                TempData["message"] = CartHasChanged;
            }
        }

        return Redirect($"/shop/customers/{customerId}/cart");
    }

    [HttpPost("customers/{customerId:guid}/cart/checkout")]
    public async Task<IActionResult> CheckOut(Guid customerId, [FromForm] long version, CancellationToken ct)
    {
        var cartId = await customerShoppingCarts.CurrentOf(customerId, ct);
        if (cartId == null)
            return Redirect($"/shop/customers/{customerId}/cart");

        try
        {
            await shoppingCarts.CheckOut(new CheckOutShoppingCart(cartId, version, null, null), ct);
        }
        catch (Exception failed) when (failed is ConcurrencyException or InvalidOperationException)
        {
            TempData["message"] = CartHasChanged;
            return Redirect($"/shop/customers/{customerId}/cart");
        }

        if (!await shoppingCarts.IsCheckedOut(cartId, ct))
        {
            TempData["message"] = "Some prices have changed. Check the new prices and check out again.";
            return Redirect($"/shop/customers/{customerId}/cart");
        }

        return Redirect($"/shop/customers/{customerId}/orders/{new ShoppingCartId(cartId).Tail}");
    }

    public static string Price(double amount) =>
        $"${amount.ToString("#,##0.00", CultureInfo.InvariantCulture)}";

    private async Task<Cart?> CartOf(Guid customerId, CancellationToken ct) =>
        await customerShoppingCarts.CurrentOf(customerId, ct) is { } cartId
            ? await carts.LoadAsync<Cart>(cartId, ct)
            : null;
}
