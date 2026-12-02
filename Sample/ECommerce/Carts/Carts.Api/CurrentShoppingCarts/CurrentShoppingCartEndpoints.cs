using System.ComponentModel.DataAnnotations;
using Carts.CurrentShoppingCarts;
using ECommerce.ServiceDefaults;
using Microsoft.AspNetCore.Mvc;

namespace Carts.Api.CurrentShoppingCarts;

public static class CurrentShoppingCartEndpoints
{
    private const string Document = "shopping_carts";
    private const string Tag = "Shopping carts";
    private const string CartVersion = "The cart's version, such as W/\"2\"";

    public static IEndpointRouteBuilder MapCurrentShoppingCartEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var current = endpoints.MapGroup("/customers/{customerId}/shopping-carts/current")
            .WithGroupName(Document)
            .WithTags(Tag);

        current.MapGet("",
                (Guid customerId, [FromHeader(Name = "If-None-Match")] string? ifNoneMatch) => NotImplemented())
            .WithName("Cart")
            .Produces<Cart>()
            .Produces<Cart>(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithMetadata(new ResponseHeader(StatusCodes.Status200OK, "ETag", CartVersion));

        current.MapPost("/product-items",
                (Guid customerId, AddProductItemRequest request) => NotImplemented())
            .WithName("AddProductItemToShoppingCart")
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithMetadata(new ResponseHeader(StatusCodes.Status200OK, "ETag", CartVersion));

        current.MapDelete("/product-items",
                (
                    Guid customerId,
                    [FromQuery] Guid productId,
                    [FromQuery] int quantity,
                    [FromHeader(Name = "If-Match")][Required] string? ifMatch
                ) => NotImplemented())
            .WithName("RemoveProductItemFromShoppingCart")
            .Produces(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status412PreconditionFailed)
            .ProducesProblem(StatusCodes.Status428PreconditionRequired)
            .WithMetadata(new ResponseHeader(StatusCodes.Status200OK, "ETag", CartVersion));

        current.MapPost("/checkout",
                (Guid customerId, [FromHeader(Name = "If-Match")][Required] string? ifMatch) => NotImplemented())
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

    private static IResult NotImplemented() =>
        Results.Problem(statusCode: StatusCodes.Status501NotImplemented);
}
