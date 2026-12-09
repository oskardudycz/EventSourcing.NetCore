using Core.Ids;
using Core.Projections;
using Core.WebApi.Headers;
using Htmx;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Orders.Api.CustomerOrders;
using Orders.CustomerOrders;
using Orders.Messaging;
using Orders.OrderStatuses;

namespace Orders.Api.Shop;

[ApiExplorerSettings(IgnoreApi = true)]
[Route("shop")]
public class OrderPages(
    OrderFacade orders,
    Orders.CustomerOrders.CustomerOrders customerOrders,
    Orders.OrderStatuses.OrderStatuses orderStatuses,
    LongPollingDeadline longPolling
): Controller
{
    public record OrdersPage(Guid CustomerId, IReadOnlyList<CustomerOrder> Orders);

    public record OrderPage(Guid CustomerId, string OrderTail, string OrderId, string OrderNumber);

    public record OrderStatusPage(
        OrderPage Order,
        OrderStatus Status,
        string NewsHeaders,
        string PaymentTail,
        bool CanPayNow,
        bool CanRetryPayment,
        bool CanCancel,
        IReadOnlyDictionary<Guid, string> ProductNames
    );

    [HttpGet("customers/{customerId:guid}/orders")]
    public async Task<IActionResult> ShowOrders(Guid customerId, CancellationToken ct) =>
        View("Orders", new OrdersPage(customerId, await customerOrders.Of(customerId, ct)));

    [HttpGet("customers/{customerId:guid}/orders/{orderId}")]
    public async Task<IActionResult> ShowOrderStatus(
        Guid customerId,
        string orderId,
        [FromHeader(Name = "If-None-Match")] string? ifNoneMatch,
        CancellationToken ct
    )
    {
        var page = PageOf(customerId, orderId);

        if (Request.IsHtmx())
            return await OrderStatusNews(page, ifNoneMatch, ct);

        if (await LongPolling.RetryIfNotFound(OrderStatusOf(orderId), longPolling.Deadline, ct) == null)
            return View("OrderPlacing", page);

        return View("OrderStatus", Describe(page, await StatusOf(customerId, orderId, ct)));
    }

    [HttpPost("customers/{customerId:guid}/orders/{orderId}/cancel")]
    public async Task<IActionResult> Cancel(Guid customerId, string orderId, CancellationToken ct)
    {
        var status = await StatusOf(customerId, orderId, ct);
        await orders.CancelOrder(new CancelOrder(status.OrderId, CancellationReason.Requested, null), ct);

        return Redirect($"/shop/customers/{customerId}/orders/{orderId}");
    }

    [HttpPost("customers/{customerId:guid}/orders/{orderId}/retry-payment")]
    public async Task<IActionResult> RetryPayment(Guid customerId, string orderId, CancellationToken ct)
    {
        var status = await StatusOf(customerId, orderId, ct);
        await orders.RetryOrderPayment(new RetryOrderPayment(status.OrderId, null), ct);

        return Redirect($"/shop/customers/{customerId}/orders/{orderId}");
    }

    private async Task<IActionResult> OrderStatusNews(OrderPage page, string? ifNoneMatch, CancellationToken ct)
    {
        var seen = ifNoneMatch != null && EntityTagHeaderValue.TryParse(ifNoneMatch, out var eTag)
                                       && eTag.TryGetVersion(out var version)
            ? version
            : long.MinValue;
        var status = await LongPolling.RetryUntil(
            OrderStatusOf(page.OrderTail), found => found.Version > seen, longPolling.Deadline, ct);

        if (status == null)
            return PartialView("_OrderPlacing", page);

        Response.SetETagResponseHeader(status.Version);
        if (status.Version <= seen)
            return StatusCode(StatusCodes.Status304NotModified);

        return PartialView("_OrderStatus", Describe(page, await StatusOf(page.CustomerId, page.OrderTail, ct)));
    }

    private Func<CancellationToken, Task<OrderStatusDocument?>> OrderStatusOf(string orderId) =>
        token => orderStatuses.Get(OrderFacade.IdOf(orderId), token);

    private async Task<OrderStatus> StatusOf(Guid customerId, string orderId, CancellationToken ct) =>
        (await CustomerOrderEndpoints.FindStatus(orderStatuses, customerId, orderId, ct))?.ToResponse()
        ?? throw new KeyNotFoundException("Order not found");

    private static OrderPage PageOf(Guid customerId, string orderId)
    {
        var id = OrderFacade.IdOf(orderId);

        return new OrderPage(customerId, orderId, id.Value, id.Number);
    }

    private static OrderStatusPage Describe(OrderPage page, OrderStatus status) =>
        new(
            page,
            status,
            $"{{\"If-None-Match\": \"{$"W/\"{status.Version}\"".Replace("\"", "\\\"")}\"}}",
            Urns.TailOf(status.PaymentId),
            status.Actions.Contains(OrderAction.PayNow),
            status.Actions.Contains(OrderAction.RetryPayment),
            status.Actions.Contains(OrderAction.CancelOrder),
            DemoProducts.Names());
}
