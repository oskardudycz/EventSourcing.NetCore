using Core.Commands;
using Core.Ids;
using Core.Marten.Commands;

namespace Orders.Messaging;

public class OrderFacade(
    CommandHandler<OrderId, Order, OrderEvent> commandHandler,
    PaymentTerms paymentTerms,
    TimeProvider timeProvider
):
    ICommandHandler<PlaceOrder>,
    ICommandHandler<RecordOrderPaymentAuthorization>,
    ICommandHandler<RecordOrderStockReservation>,
    ICommandHandler<RecordOrderPackageSent>,
    ICommandHandler<RecordOrderPaymentCapture>,
    ICommandHandler<RecordOrderPaymentFailure>,
    ICommandHandler<RecordOrderShipmentFailure>,
    ICommandHandler<CloseUnpaidOrder>
{
    public static string MapToStreamId(OrderId orderId) => $"Order-{orderId.Tail}";

    public static OrderId IdOf(string orderTail) => new(Urns.Of("ecommerce", "order", orderTail));

    public async Task<bool> IsPlaced(OrderId orderId, CancellationToken ct) =>
        (await commandHandler.Get(orderId, ct)).OrderId != null;

    public Task Handle(PlaceOrder command, CancellationToken ct) =>
        commandHandler.Handle(new OrderId(command.OrderId), command with { Now = timeProvider.GetUtcNow() },
            OrderDecider.Place, ct);

    public Task Handle(RecordOrderPaymentAuthorization command, CancellationToken ct) =>
        commandHandler.Handle(new OrderId(command.OrderId), command, OrderDecider.RecordPaymentAuthorization, ct);

    public Task Handle(RecordOrderStockReservation command, CancellationToken ct) =>
        commandHandler.Handle(new OrderId(command.OrderId), command, OrderDecider.RecordStockReservation, ct);

    public Task Handle(RecordOrderPackageSent command, CancellationToken ct) =>
        commandHandler.Handle(new OrderId(command.OrderId), command, OrderDecider.RecordPackageSent, ct);

    public Task Handle(RecordOrderPaymentCapture command, CancellationToken ct) =>
        commandHandler.Handle(new OrderId(command.OrderId), command, OrderDecider.RecordPaymentCapture, ct);

    public Task Handle(RecordOrderPaymentFailure command, CancellationToken ct) =>
        commandHandler.Handle(new OrderId(command.OrderId),
            command with { DueAt = paymentTerms.DueAt(command.FailedAt) }, OrderDecider.RecordPaymentFailure, ct);

    public Task Handle(RecordOrderShipmentFailure command, CancellationToken ct) =>
        commandHandler.Handle(new OrderId(command.OrderId), command, OrderDecider.RecordShipmentFailure, ct);

    public Task Handle(CloseUnpaidOrder command, CancellationToken ct) =>
        commandHandler.HandleForTheCustomerOfTheStream(new OrderId(command.OrderId), command with { Now = timeProvider.GetUtcNow() },
            OrderDecider.CloseUnpaid, ct);

    public Task RetryOrderPayment(RetryOrderPayment command, CancellationToken ct) =>
        commandHandler.Handle(new OrderId(command.OrderId), command with { Now = timeProvider.GetUtcNow() },
            OrderDecider.RetryPayment, ct);

    public Task CancelOrder(CancelOrder command, CancellationToken ct) =>
        commandHandler.Handle(new OrderId(command.OrderId), command with { Now = timeProvider.GetUtcNow() },
            OrderDecider.Cancel, ct);
}
