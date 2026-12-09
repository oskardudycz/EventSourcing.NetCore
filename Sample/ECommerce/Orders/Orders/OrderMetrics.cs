using System.Diagnostics.Metrics;
using Core.OpenTelemetry;
using Orders.Pending;
using Orders.Unpaid;
using static Orders.Messaging.OrderEvent;

namespace Orders;

public class OrderMetrics: IDisposable
{
    private const string Stage = "ecommerce.order.stage";

    private readonly Meter meter;
    private readonly Histogram<double> revenue;
    private readonly Histogram<double> leadTime;

    public OrderMetrics(IMeterFactory meterFactory, PendingOrders pendingOrders,
        OrdersAwaitingPayment ordersAwaitingPayment)
    {
        meter = meterFactory.Create(ActivitySourceProvider.DefaultSourceName);

        revenue = meter.CreateHistogram<double>(
            "ecommerce.order.revenue", unit: "dollars", description: "The amounts charged for completed orders");
        leadTime = meter.CreateHistogram<double>(
            "ecommerce.order.lead.time", unit: "ms", description: "Time from placing an order to the stage");
        meter.CreateObservableGauge("ecommerce.orders.in.progress",
            () => pendingOrders.Count(CancellationToken.None).GetAwaiter().GetResult(),
            description: "Orders placed and not yet completed, canceled or closed unpaid");
        meter.CreateObservableGauge("ecommerce.orders.awaiting.payment",
            () => ordersAwaitingPayment.Count(CancellationToken.None).GetAwaiter().GetResult(),
            description: "Orders whose payment failed and that wait for the customer to pay again");
    }

    public void Appended(string streamId, IReadOnlyList<Messaging.OrderEvent> pastEvents,
        IReadOnlyList<Messaging.OrderEvent> appendedEvents)
    {
        foreach (var @event in appendedEvents)
        {
            switch (@event)
            {
                case OrderConfirmed confirmed:
                    RecordLeadTime("paid", SincePlaced(pastEvents, appendedEvents, confirmed.ConfirmedAt));
                    break;
                case OrderPackageSent packageSent:
                    RecordLeadTime("sent", SincePlaced(pastEvents, appendedEvents, packageSent.SentAt));
                    break;
                case OrderPaymentCaptured captured:
                    revenue.Record(captured.Amount);
                    break;
                case OrderCompleted completed:
                    RecordLeadTime("completed", SincePlaced(pastEvents, appendedEvents, completed.CompletedAt));
                    break;
            }
        }
    }

    private void RecordLeadTime(string stage, TimeSpan duration) =>
        leadTime.Record(duration.TotalMilliseconds, new KeyValuePair<string, object?>(Stage, stage));

    private static TimeSpan SincePlaced(IReadOnlyList<Messaging.OrderEvent> pastEvents,
        IReadOnlyList<Messaging.OrderEvent> appendedEvents, DateTimeOffset at) =>
        pastEvents.Concat(appendedEvents)
            .OfType<OrderPlaced>()
            .Select(placed => at - placed.PlacedAt)
            .DefaultIfEmpty(TimeSpan.Zero)
            .First();

    public void Dispose() => meter.Dispose();
}
