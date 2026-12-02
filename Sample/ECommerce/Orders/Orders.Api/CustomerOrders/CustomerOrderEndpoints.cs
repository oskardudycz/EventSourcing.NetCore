using ECommerce.ServiceDefaults;
using Microsoft.AspNetCore.Mvc;
using Orders.CustomerOrders;

namespace Orders.Api.CustomerOrders;

public static class CustomerOrderEndpoints
{
    private const string Document = "orders";
    private const string Tag = "Orders";

    public static IEndpointRouteBuilder MapCustomerOrderEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var orders = endpoints.MapGroup("/customers/{customerId}/orders")
            .WithGroupName(Document)
            .WithTags(Tag);

        orders.MapGet("", (Guid customerId) => NotImplemented())
            .WithName("CustomerOrders")
            .Produces<IReadOnlyList<CustomerOrder>>();

        orders.MapGet("/{orderId}",
                (Guid customerId, string orderId, [FromHeader(Name = "If-None-Match")] string? ifNoneMatch) =>
                    NotImplemented())
            .WithName("OrderStatus")
            .Produces<OrderStatus>()
            .Produces<OrderStatus>(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithMetadata(
                new ResponseHeader(StatusCodes.Status200OK, "ETag", "The order's version, such as W/\"2\""),
                new ResponseHeader(StatusCodes.Status503ServiceUnavailable, "Retry-After",
                    "Seconds to wait before asking again"));

        orders.MapPost("/{orderId}/cancel", (Guid customerId, string orderId) => NotImplemented())
            .WithName("CancelOrder")
            .Produces(StatusCodes.Status202Accepted);

        orders.MapPost("/{orderId}/retry-payment", (Guid customerId, string orderId) => NotImplemented())
            .WithName("RetryOrderPayment")
            .Produces(StatusCodes.Status202Accepted);

        orders.MapPost("/{orderId}/payments/{paymentId}/checkout-session",
                (Guid customerId, string orderId, string paymentId) => NotImplemented())
            .WithName("CreateCheckoutSession")
            .Produces(StatusCodes.Status200OK);

        return endpoints;
    }

    private static IResult NotImplemented() =>
        Results.Problem(statusCode: StatusCodes.Status501NotImplemented);
}
