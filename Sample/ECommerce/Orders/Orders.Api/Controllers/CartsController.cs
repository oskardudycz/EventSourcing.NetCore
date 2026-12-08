using Core.Commands;
using Core.Ids;
using Marten;
using Marten.AspNetCore;
using Marten.Pagination;
using Microsoft.AspNetCore.Mvc;
using Orders.Api.Requests.Carts;
using Orders.Orders.CancellingOrder;
using Orders.Orders.CompletingOrder;
using Orders.Orders.GettingOrderStatus;
using Orders.Orders.GettingPending;
using Orders.Orders.InitializingOrder;
using Orders.Orders.RecordingOrderPayment;
using Orders.Products;

namespace Orders.Api.Controllers;

[Route("api/[controller]")]
public class OrdersController(
    IQuerySession querySession,
    IIdGenerator idGenerator
)
    : Controller
{
    [HttpPost]
    public async Task<IActionResult> InitOrder(
        [FromBody] InitOrderRequest? request,
        [FromServices] ICommandHandler<InitializeOrder> handle,
        CancellationToken ct
    )
    {
        var orderId = idGenerator.New();

        var command = InitializeOrder.Create(
            orderId,
            request?.ClientId,
            request?.ProductItems?.Select(
                pi => PricedProductItem.Create(pi.ProductId, pi.Quantity, pi.UnitPrice)).ToList(),
            request?.TotalPrice
        );

        await handle.Handle(command, ct);

        return Created($"/api/Orders/{orderId}", orderId);
    }

    [HttpPost("{id}/products")]
    public async Task<IActionResult> RecordOrderPayment(
        Guid id,
        [FromBody] RecordOrderPaymentRequest? request,
        [FromServices] ICommandHandler<RecordOrderPayment> handle,
        CancellationToken ct
    )
    {
        var command = Orders.RecordingOrderPayment.RecordOrderPayment.Create(
            id,
            request?.PaymentId,
            request?.PaymentRecordedAt
        );

        await handle.Handle(command, ct);

        return Ok();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> CancelOrder(
        Guid id,
        [FromBody] CancelOrderRequest? request,
        [FromServices] ICommandHandler<CancelOrder> handle,
        CancellationToken ct
    )
    {
        var command = Orders.CancellingOrder.CancelOrder.Create(
            id,
            request?.CancellationReason
        );

        await handle.Handle(command, ct);

        return Ok();
    }

    [HttpPut("{id}/confirmation")]
    public async Task<IActionResult> ConfirmOrder(
        Guid id,
        [FromServices] ICommandHandler<CompleteOrder> handle,
        CancellationToken ct
    )
    {
        var command = CompleteOrder.For(
            id
        );

        await handle.Handle(command, ct);

        return Ok();
    }

    [HttpGet("{id}")]
    public Task GetStatus(Guid id) =>
        querySession.Json.WriteById<OrderDetails>(id, HttpContext);

    [HttpGet]
    public Task<IPagedList<PendingOrder>> GetPending(
        [FromQuery] int? pageNumber,
        [FromQuery] int? pageSize,
        CancellationToken ct
    ) =>
        querySession.Query<PendingOrder>().ToPagedListAsync(pageNumber ?? 1, pageSize ?? 10, ct);
}
