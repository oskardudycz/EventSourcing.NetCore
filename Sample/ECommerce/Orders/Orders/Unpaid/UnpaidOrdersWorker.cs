using Core.Messaging;
using Orders.Messaging;

namespace Orders.Unpaid;

public class UnpaidOrdersWorker(OrdersAwaitingPayment ordersAwaitingPayment, IMessageBus messageBus)
{
    public async Task Handle(DateTimeOffset now, CancellationToken ct)
    {
        foreach (var orderId in await ordersAwaitingPayment.OverdueAt(now, ct))
        {
            using var flow = MessageContext.NewFlow("close unpaid order");
            await messageBus.Publish([new CloseUnpaidOrder(orderId.Value, null)], ct);
        }
    }
}
