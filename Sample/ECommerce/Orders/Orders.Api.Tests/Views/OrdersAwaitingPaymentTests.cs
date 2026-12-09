using Orders.Messaging;
using Orders.Unpaid;
using Shouldly;
using Xunit;
using static Orders.Messaging.OrderEvent;

namespace Orders.Api.Tests.Views;

public class OrdersAwaitingPaymentTests(TestPostgres postgres): IAsyncDisposable
{
    private readonly OrdersStore store = new(postgres);
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly OrderId orderId = OrderId.Of(Guid.NewGuid());
    private readonly DateTimeOffset failedAt = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    private OrdersAwaitingPayment OrdersAwaitingPayment => new(store.Store);
    private string StreamId => OrderFacade.MapToStreamId(orderId);
    private DateTimeOffset DueAt => failedAt.AddDays(14);

    [Fact]
    public async Task FailedPaymentIsOverdueFromTheDateTheOrderGaveTheCustomer()
    {
        await Fail();

        (await OrdersAwaitingPayment.OverdueAt(DueAt, ct)).Count(id => id == orderId).ShouldBe(1);
        (await OrdersAwaitingPayment.OverdueAt(DueAt.AddMinutes(-1), ct)).ShouldNotContain(orderId);
    }

    [Fact]
    public async Task CompletedOrderStopsWaiting()
    {
        await Fail();

        await store.Append(StreamId, new OrderCompleted(orderId, failedAt));

        (await OrdersAwaitingPayment.OverdueAt(DueAt, ct)).ShouldNotContain(orderId);
    }

    [Fact]
    public async Task OrderClosedUnpaidStopsWaiting()
    {
        await Fail();

        await store.Append(StreamId, new OrderClosedUnpaid(orderId, DueAt));

        (await OrdersAwaitingPayment.OverdueAt(DueAt, ct)).ShouldNotContain(orderId);
    }

    [Fact]
    public async Task CanceledOrderStopsWaiting()
    {
        await Fail();

        await store.Append(StreamId,
            new OrderCanceled(orderId, PaymentId.DerivedFrom(orderId.Value).Value, Order.PaymentStatus.NotAuthorized,
                null, Order.ShipmentStatus.NotReserved, CancellationReason.PaymentFailed, failedAt));

        (await OrdersAwaitingPayment.OverdueAt(DueAt, ct)).ShouldNotContain(orderId);
    }

    [Fact]
    public async Task EventsDeliveredTwiceLeaveASingleOrderWaiting()
    {
        await Fail();
        await Fail();

        (await OrdersAwaitingPayment.OverdueAt(DueAt, ct)).Count(id => id == orderId).ShouldBe(1);

        var completed = new OrderCompleted(orderId, failedAt);
        await store.Append(StreamId, completed);
        await store.Append(StreamId, completed);

        (await OrdersAwaitingPayment.OverdueAt(DueAt, ct)).ShouldNotContain(orderId);
    }

    public ValueTask DisposeAsync() => store.DisposeAsync();

    private Task Fail() => store.Append(StreamId, new OrderPaymentFailed(orderId, failedAt, DueAt));
}
