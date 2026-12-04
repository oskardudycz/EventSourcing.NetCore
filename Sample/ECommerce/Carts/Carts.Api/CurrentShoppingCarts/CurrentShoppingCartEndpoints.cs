using System.ComponentModel.DataAnnotations;
using Carts.CurrentCart;
using Carts.CurrentShoppingCarts;
using Carts.Messaging;
using Core.Projections;
using Core.WebApi.Headers;
using Core.WebApi.Http;
using ECommerce.ServiceDefaults;
using Marten;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using static Carts.Messaging.ShoppingCartCommand;

namespace Carts.Api.CurrentShoppingCarts;

public static class CurrentShoppingCartEndpoints
{
    private const string Document = "shopping_carts";
    private const string Tag = "Shopping carts";
    private const string CartVersion = "The cart's version, such as W/\"2\"";

    private const string IfMatchNeedsTheVersion =
        "If-Match must hold the version of the cart you read, such as W/\"2\", from the cart's ETag.";

    public static IEndpointRouteBuilder MapCurrentShoppingCartEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var current = endpoints.MapGroup("/customers/{customerId}/shopping-carts/current")
            .WithGroupName(Document)
            .WithTags(Tag);

        current.MapGet("",
                (
                    Guid customerId,
                    [FromHeader(Name = "If-None-Match")] string? ifNoneMatch,
                    [FromServices] CustomerShoppingCarts customerShoppingCarts,
                    [FromServices] IQuerySession session,
                    [FromServices] LongPollingDeadline longPolling,
                    CancellationToken ct
                ) =>
                    ConditionalRead.NewerThan(
                        ifNoneMatch,
                        token => CurrentCart(customerShoppingCarts, session, customerId, token),
                        () => NoOpenCart(customerId),
                        longPolling.Deadline,
                        ct
                    ))
            .WithName("Cart")
            .Produces<Cart>()
            .Produces<Cart>(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithMetadata(new ResponseHeader(StatusCodes.Status200OK, "ETag", CartVersion));

        current.MapPost("/product-items",
                async (
                    Guid customerId,
                    AddProductItemRequest request,
                    [FromServices] ShoppingCartFacade shoppingCarts,
                    CancellationToken ct
                ) =>
                {
                    var version = await shoppingCarts.AddProductItem(
                        customerId, new ProductItem(request.ProductId, request.Quantity), ct);

                    return Results.Ok().WithETag(version);
                })
            .WithName("AddProductItemToShoppingCart")
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithMetadata(new ResponseHeader(StatusCodes.Status200OK, "ETag", CartVersion));

        current.MapDelete("/product-items",
                async (
                    Guid customerId,
                    [FromQuery] Guid productId,
                    [FromQuery] int quantity,
                    [FromHeader(Name = "If-Match")][Required] string? ifMatch,
                    [FromServices] ShoppingCartFacade shoppingCarts,
                    [FromServices] CustomerShoppingCarts customerShoppingCarts,
                    [FromServices] LongPollingDeadline longPolling,
                    CancellationToken ct
                ) =>
                {
                    var shoppingCartId = await CurrentCartOf(customerShoppingCarts, customerId, longPolling, ct);
                    var version = await shoppingCarts.RemoveProductItem(
                        new RemoveProductItemFromShoppingCart(
                            shoppingCartId, new ProductItem(productId, quantity), VersionOf(ifMatch), null),
                        ct);

                    return Results.Ok().WithETag(version);
                })
            .WithName("RemoveProductItemFromShoppingCart")
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .WithMetadata(new ResponseHeader(StatusCodes.Status200OK, "ETag", CartVersion));

        current.MapPost("/checkout",
                async (
                    Guid customerId,
                    [FromHeader(Name = "If-Match")][Required] string? ifMatch,
                    [FromServices] ShoppingCartFacade shoppingCarts,
                    [FromServices] CustomerShoppingCarts customerShoppingCarts,
                    [FromServices] LongPollingDeadline longPolling,
                    CancellationToken ct
                ) =>
                {
                    var shoppingCartId = await CurrentCartOf(customerShoppingCarts, customerId, longPolling, ct);
                    var version = await shoppingCarts.CheckOut(
                        new CheckOutShoppingCart(shoppingCartId, VersionOf(ifMatch), null, null), ct);

                    if (!await shoppingCarts.IsCheckedOut(shoppingCartId, ct))
                        return Results.Problem(
                                statusCode: StatusCodes.Status409Conflict,
                                detail: "Prices changed. Read the cart and check out again.")
                            .WithETag(version);

                    return Results.Accepted(
                        $"/customers/{customerId}/orders/{new ShoppingCartId(shoppingCartId).Tail}");
                })
            .WithName("CheckOutShoppingCart")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .WithMetadata(
                new ResponseHeader(StatusCodes.Status202Accepted, "Location", "The order's status"),
                new ResponseHeader(StatusCodes.Status409Conflict, "ETag", CartVersion));

        return endpoints;
    }

    private static long VersionOf(string? ifMatch)
    {
        if (ifMatch == null)
            throw new PreconditionRequiredException(IfMatchNeedsTheVersion);

        if (!EntityTagHeaderValue.TryParseList([ifMatch], out var eTags) || eTags.Count == 0)
            throw new ArgumentException(IfMatchNeedsTheVersion);

        if (eTags.Any(eTag => eTag.Equals(EntityTagHeaderValue.Any)))
            throw new PreconditionRequiredException(IfMatchNeedsTheVersion);

        return eTags[0].TryGetVersion(out var version)
            ? version
            : throw new ArgumentException(IfMatchNeedsTheVersion);
    }

    private static async Task<Cart?> CurrentCart(
        CustomerShoppingCarts customerShoppingCarts,
        IQuerySession session,
        Guid customerId,
        CancellationToken ct
    ) =>
        await customerShoppingCarts.CurrentOf(customerId, ct) is { } shoppingCartId
            ? await session.LoadAsync<Cart>(shoppingCartId, ct)
            : null;

    private static async Task<string> CurrentCartOf(
        CustomerShoppingCarts customerShoppingCarts,
        Guid customerId,
        LongPollingDeadline longPolling,
        CancellationToken ct
    ) =>
        await LongPolling.RetryIfNotFound(token => customerShoppingCarts.CurrentOf(customerId, token),
            longPolling.Deadline, ct)
        ?? throw NoOpenCart(customerId);

    private static KeyNotFoundException NoOpenCart(Guid customerId) =>
        new($"Customer '{customerId}' has no open cart");
}

public record LongPollingDeadline(TimeSpan Deadline);
