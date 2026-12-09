using Core.Projections;
using Core.WebApi.Http;
using ECommerce.ServiceDefaults;
using Microsoft.AspNetCore.Mvc;
using Orders.Api.Payments;
using Orders.CustomerOrders;
using Orders.Messaging;
using Orders.OrderStatuses;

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

        orders.MapGet("",
                async (Guid customerId, [FromServices] Orders.CustomerOrders.CustomerOrders customerOrders,
                        CancellationToken ct) =>
                    Results.Ok(await customerOrders.Of(customerId, ct)))
            .WithName("CustomerOrders")
            .Produces<IReadOnlyList<CustomerOrder>>();

        orders.MapGet("/{orderId}",
                async (
                    Guid customerId,
                    string orderId,
                    [FromHeader(Name = "If-None-Match")] string? ifNoneMatch,
                    [FromServices] Orders.OrderStatuses.OrderStatuses orderStatuses,
                    [FromServices] LongPollingDeadline longPolling,
                    CancellationToken ct
                ) =>
                    await ConditionalRead.NewerThan(
                        ifNoneMatch,
                        async token => (await FindStatus(orderStatuses, customerId, orderId, token))?.ToResponse(),
                        () => NotFound(orderId),
                        longPolling.Deadline,
                        ct))
            .WithName("OrderStatus")
            .Produces<OrderStatus>()
            .Produces<OrderStatus>(StatusCodes.Status304NotModified)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithMetadata(
                new ResponseHeader(StatusCodes.Status200OK, "ETag", "The order's version, such as W/\"2\""),
                new ResponseHeader(StatusCodes.Status503ServiceUnavailable, "Retry-After",
                    "Seconds to wait before asking again"));

        orders.MapPost("/{orderId}/cancel",
                async (
                    Guid customerId,
                    string orderId,
                    [FromServices] OrderFacade facade,
                    [FromServices] Orders.OrderStatuses.OrderStatuses orderStatuses,
                    [FromServices] LongPollingDeadline longPolling,
                    CancellationToken ct
                ) =>
                {
                    var status = await StatusOf(orderStatuses, longPolling, customerId, orderId, ct);
                    await facade.CancelOrder(new CancelOrder(status.OrderId, CancellationReason.Requested, null), ct);

                    return Results.Accepted();
                })
            .WithName("CancelOrder")
            .Produces(StatusCodes.Status202Accepted);

        orders.MapPost("/{orderId}/retry-payment",
                async (
                    Guid customerId,
                    string orderId,
                    [FromServices] OrderFacade facade,
                    [FromServices] Orders.OrderStatuses.OrderStatuses orderStatuses,
                    [FromServices] LongPollingDeadline longPolling,
                    CancellationToken ct
                ) =>
                {
                    var status = await StatusOf(orderStatuses, longPolling, customerId, orderId, ct);
                    await facade.RetryOrderPayment(new RetryOrderPayment(status.OrderId, null), ct);

                    return Results.Accepted();
                })
            .WithName("RetryOrderPayment")
            .Produces(StatusCodes.Status202Accepted);

        orders.MapPost("/{orderId}/payments/{paymentId}/checkout-session",
                async (
                    Guid customerId,
                    string orderId,
                    string paymentId,
                    HttpContext context,
                    [FromServices] Orders.OrderStatuses.OrderStatuses orderStatuses,
                    [FromServices] LongPollingDeadline longPolling,
                    [FromServices] PaymentsClient payments,
                    CancellationToken ct
                ) =>
                {
                    var status = await StatusOf(orderStatuses, longPolling, customerId, orderId, ct);
                    var request = context.Request;
                    var orderStatusPage =
                        new Uri($"{request.Scheme}://{request.Host}{request.PathBase}/shop/customers/{customerId}/orders/{orderId}");

                    var session = await payments.CreateCheckoutSession(
                        paymentId,
                        new CreateCheckoutSessionRequest(status.OrderId, orderStatusPage, orderStatusPage),
                        ct);

                    context.Response.Headers.Location = session.Url.ToString();

                    return Results.StatusCode(StatusCodes.Status303SeeOther);
                })
            .WithName("CreateCheckoutSession")
            .Produces(StatusCodes.Status200OK);

        return endpoints;
    }

    internal static async Task<OrderStatusDocument> StatusOf(
        Orders.OrderStatuses.OrderStatuses orderStatuses,
        LongPollingDeadline longPolling,
        Guid customerId,
        string orderId,
        CancellationToken ct
    ) =>
        await LongPolling.RetryIfNotFound(
            token => FindStatus(orderStatuses, customerId, orderId, token), longPolling.Deadline, ct)
        ?? throw NotFound(orderId);

    internal static async Task<OrderStatusDocument?> FindStatus(
        Orders.OrderStatuses.OrderStatuses orderStatuses,
        Guid customerId,
        string orderId,
        CancellationToken ct
    ) =>
        await orderStatuses.Get(OrderFacade.IdOf(orderId), ct) is { } status && status.CustomerId == customerId
            ? status
            : null;

    private static KeyNotFoundException NotFound(string orderId) => new($"Order '{orderId}' was not found");
}

public record LongPollingDeadline(TimeSpan Deadline);
