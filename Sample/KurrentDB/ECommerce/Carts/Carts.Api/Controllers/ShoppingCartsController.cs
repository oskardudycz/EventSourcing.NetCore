using Carts.Api.Requests;
using Carts.ShoppingCarts.CancelingCart;
using Carts.ShoppingCarts.ConfirmingCart;
using Carts.ShoppingCarts.GettingCartAtVersion;
using Carts.ShoppingCarts.GettingCartById;
using Carts.ShoppingCarts.GettingCartHistory;
using Carts.ShoppingCarts.GettingCarts;
using Carts.ShoppingCarts.OpeningCart;
using Carts.ShoppingCarts.Products;
using Core.Commands;
using Core.Ids;
using Core.Marten.Responses;
using Core.Queries;
using Core.Responses;
using Core.WebApi.Headers;
using Marten.Pagination;
using Microsoft.AspNetCore.Mvc;

using static Core.WebApi.Headers.ETagExtensions;

namespace Carts.Api.Controllers;

[Route("api/[controller]")]
public class ShoppingCartsController(
    IQueryBus queryBus,
    IIdGenerator idGenerator)
    : Controller
{
    [HttpPost]
    public async Task<IActionResult> OpenCart(
        [FromBody] OpenShoppingCartRequest? request,
        [FromServices] ICommandHandler<OpenShoppingCart> handle,
        CancellationToken ct
    )
    {
        var cartId = idGenerator.New();

        var command = OpenShoppingCart.Create(
            cartId,
            request?.ClientId
        );

        await handle.Handle(command, ct);

        return Created($"/api/ShoppingCarts/{cartId}", cartId);
    }

    [HttpPost("{id}/products")]
    public async Task<IActionResult> AddProduct(
        Guid id,
        [FromBody] AddProductRequest? request,
        [FromServices] ICommandHandler<ShoppingCarts.AddingProduct.AddProduct> handle,
        CancellationToken ct
    )
    {
        var command = ShoppingCarts.AddingProduct.AddProduct.Create(
            id,
            ProductItem.From(
                request?.ProductItem?.ProductId,
                request?.ProductItem?.Quantity
            )
        );

        await handle.Handle(command, ct);

        return Ok();
    }

    [HttpDelete("{id}/products/{productId}")]
    public async Task<IActionResult> RemoveProduct(
        Guid id,
        [FromRoute] Guid? productId,
        [FromQuery] int? quantity,
        [FromQuery] decimal? unitPrice,
        [FromServices] ICommandHandler<ShoppingCarts.RemovingProduct.RemoveProduct> handle,
        CancellationToken ct
    )
    {
        var command = ShoppingCarts.RemovingProduct.RemoveProduct.Create(
            id,
            PricedProductItem.From(
                ProductItem.From(
                    productId,
                    quantity
                ),
                unitPrice
            )
        );

        await handle.Handle(command, ct);

        return NoContent();
    }

    [HttpPut("{id}/confirmation")]
    public async Task<IActionResult> ConfirmCart(
        Guid id,
        [FromServices] ICommandHandler<ConfirmShoppingCart> handle,
        CancellationToken ct
    )
    {
        var command = ConfirmShoppingCart.Create(
            id
        );

        await handle.Handle(command, ct);

        return Ok();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> CancelCart(
        Guid id,
        [FromServices] ICommandHandler<CancelShoppingCart> handle,
        CancellationToken ct
    )
    {
        var command = CancelShoppingCart.Create(
            id
        );

        await handle.Handle(command, ct);

        return Ok();
    }

    [HttpGet("{id}")]
    public async Task<ShoppingCartDetails> Get(
        Guid id,
        [FromIfMatchHeader] string? eTag
    )
    {
        var result = await queryBus.Query<GetCartById, ShoppingCartDetails>(
            GetCartById.From(id, eTag != null ? ToExpectedVersion(eTag) : null)
        );

        Response.TrySetETagResponseHeader(result.Version);

        return result;
    }

    [HttpGet]
    public async Task<PagedListResponse<ShoppingCartShortInfo>> Get([FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20)
    {
        var pagedList =
            await queryBus.Query<GetCarts, IPagedList<ShoppingCartShortInfo>>(GetCarts.Create(pageNumber, pageSize));

        return pagedList.ToResponse();
    }


    [HttpGet("{id}/history")]
    public async Task<PagedListResponse<CartHistory>> GetHistory(Guid id)
    {
        var pagedList = await queryBus.Query<GetCartHistory, IPagedList<CartHistory>>(GetCartHistory.Create(id));

        return pagedList.ToResponse();
    }

    [HttpGet("{id}/versions")]
    public Task<ShoppingCartDetails> GetVersion(Guid id, [FromQuery] GetCartAtVersion? query) =>
        queryBus.Query<GetCartAtVersion, ShoppingCartDetails>(GetCartAtVersion.Create(id, query?.Version));
}
