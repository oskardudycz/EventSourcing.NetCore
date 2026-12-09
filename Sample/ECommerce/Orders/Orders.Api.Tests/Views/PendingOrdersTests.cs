using Orders.CustomerOrders;
using Orders.Messaging;
using Orders.Pending;
using Shouldly;
using Xunit;
using static Orders.Messaging.OrderEvent;

namespace Orders.Api.Tests.Views;

public class PendingOrdersTests(TestPostgres postgres): IAsyncDisposable
{
    private readonly OrdersStore store = new(postgres);
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly OrderId orderId = OrderId.Of(Guid.NewGuid());
    private readonly string cartId = $"urn:ecommerce:cart:{Guid.NewGuid()}";
    private readonly Guid customerId = Guid.NewGuid();
    private readonly PricedProductItem[] productItems = [new(Guid.NewGuid(), 2, 12.5)];
    private readonly double totalPrice = 25;
    private readonly DateTimeOffset now = DateTimeOffset.UtcNow;

    private PendingOrders PendingOrders => new(store.Store);
    private DateTimeOffset Later => now.AddMinutes(10);
    private string StreamId => OrderFacade.MapToStreamId(orderId);

    [Fact]
    public async Task PlacedOrderIsOnTheList()
    {
        await Place();

        (await PendingOrders.All(ct)).Count(id => id == orderId).ShouldBe(1);
    }

    [Fact]
    public async Task CompletedOrderLeavesTheList()
    {
        await Place();

        await store.Append(StreamId, new OrderCompleted(orderId, Later));

        (await PendingOrders.All(ct)).ShouldNotContain(orderId);
    }

    [Fact]
    public async Task OrderClosedUnpaidLeavesTheList()
    {
        await Place();

        await store.Append(StreamId, new OrderClosedUnpaid(orderId, Later));

        (await PendingOrders.All(ct)).ShouldNotContain(orderId);
    }

    [Fact]
    public async Task CanceledOrderLeavesTheList()
    {
        await Place();

        await store.Append(StreamId,
            new OrderCanceled(orderId, PaymentId.DerivedFrom(orderId.Value).Value, Order.PaymentStatus.NotAuthorized,
                null, Order.ShipmentStatus.NotReserved, CancellationReason.Requested, Later));

        (await PendingOrders.All(ct)).ShouldNotContain(orderId);
    }

    public ValueTask DisposeAsync() => store.DisposeAsync();

    private Task Place() =>
        store.Append(StreamId, new OrderPlaced(orderId, cartId, customerId, productItems, totalPrice, now));
}
