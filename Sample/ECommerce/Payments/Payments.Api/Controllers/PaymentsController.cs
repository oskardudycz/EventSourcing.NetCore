using Core.Commands;
using Core.Ids;
using Microsoft.AspNetCore.Mvc;
using Payments.Api.Requests.Carts;
using Payments.Payments.CompletingPayment;
using Payments.Payments.DiscardingPayment;
using Payments.Payments.RequestingPayment;
using Payments.Payments.TimingOutPayment;

namespace Payments.Api.Controllers;

[Route("api/[controller]")]
public class PaymentsController(IIdGenerator idGenerator): Controller
{
    [HttpPost]
    public async Task<IActionResult> RequestPayment(
        [FromBody] RequestPaymentRequest? request,
        [FromServices] ICommandHandler<RequestPayment> handle,
        CancellationToken ct
    )
    {
        var paymentId = idGenerator.New();

        var command = Payments.RequestingPayment.RequestPayment.Create(
            paymentId,
            request?.OrderId,
            request?.Amount
        );

        await handle.Handle(command, ct);

        return Created($"/api/Payments/{paymentId}", paymentId);
    }

    [HttpPut("{id}/complete")]
    public async Task<IActionResult> CompletePayment(
        Guid id,
        [FromServices] ICommandHandler<CompletePayment> handle,
        CancellationToken ct
    )
    {
        var command = Payments.CompletingPayment.CompletePayment.Create(
            id
        );

        await handle.Handle(command, ct);

        return Ok();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DiscardPayment(
        Guid id,
        [FromQuery] DiscardReason? reason,
        [FromServices] ICommandHandler<DiscardPayment> handle,
        CancellationToken ct
    )
    {
        var command = Payments.DiscardingPayment.DiscardPayment.Create(id, reason);

        await handle.Handle(command, ct);

        return Ok();
    }

    [HttpPost("{id}/Timeout")]
    public async Task<IActionResult> TimeoutPayment(
        Guid id,
        [FromBody] TimeOutPaymentRequest? request,
        [FromServices] ICommandHandler<TimeOutPayment> handle,
        CancellationToken ct
    )
    {
        var command = TimeOutPayment.Create(
            id,
            request?.TimedOutAt
        );

        await handle.Handle(command, ct);

        return Ok();
    }
}
