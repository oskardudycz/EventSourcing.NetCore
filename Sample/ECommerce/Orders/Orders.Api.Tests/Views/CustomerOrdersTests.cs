using Orders.CustomerOrders;
using Shouldly;
using Xunit;

namespace Orders.Api.Tests.Views;

public class CustomerOrdersTests(TestPostgres postgres): IAsyncDisposable
{
    private readonly OrdersStore store = new(postgres);
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private OrderViewsFixture Order => field ??= new OrderViewsFixture(store);
    private Orders.CustomerOrders.CustomerOrders CustomerOrders => new(store.Store);

    [Fact]
    public async Task APlacedOrderIsListedForItsCustomerAsAwaitingPayment()
    {
        await Order.Placed();

        var listed = (await CustomerOrders.Of(Order.CustomerId, ct)).ShouldHaveSingleItem();
        listed.OrderId.ShouldBe(Order.OrderId.Value);
        listed.PlacedAt.ShouldBe(Order.Now);
        listed.TotalPrice.ShouldBe(100);
        listed.Progress.ShouldBe(Progress.AwaitingPayment);
    }

    [Fact]
    public async Task AnotherCustomersOrdersAreNotListed()
    {
        await Order.Placed();

        (await CustomerOrders.Of(Guid.NewGuid(), ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task TheOrderMovesThroughItsProgress()
    {
        await Order.Placed();
        await Order.Authorized(Order.PaymentId);
        await Order.StockReserved();
        await Order.Confirmed();
        (await ProgressOfTheOrder()).ShouldBe(Progress.Processing);

        await Order.Sent();
        (await ProgressOfTheOrder()).ShouldBe(Progress.Shipped);

        await Order.Captured();
        await Order.Completed();
        (await ProgressOfTheOrder()).ShouldBe(Progress.Completed);
    }

    [Fact]
    public async Task AFailedPaymentShowsUntilTheRetriedPaymentIsAuthorized()
    {
        await Order.Placed();
        await Order.StockReserved();
        await Order.PaymentFailed();
        (await ProgressOfTheOrder()).ShouldBe(Progress.PaymentFailed);

        await Order.Retried();
        (await ProgressOfTheOrder()).ShouldBe(Progress.AwaitingPayment);

        await Order.Authorized(Order.RetriedPaymentId);
        await Order.Confirmed();
        (await ProgressOfTheOrder()).ShouldBe(Progress.Processing);
    }

    [Fact]
    public async Task APaymentRetriedAfterShippingShowsTheOrderShippedOnceAuthorized()
    {
        await Order.Placed();
        await Order.Authorized(Order.PaymentId);
        await Order.StockReserved();
        await Order.Confirmed();
        await Order.Sent();
        await Order.PaymentFailed();
        (await ProgressOfTheOrder()).ShouldBe(Progress.PaymentFailed);

        await Order.Retried();
        await Order.Authorized(Order.RetriedPaymentId);
        (await ProgressOfTheOrder()).ShouldBe(Progress.Shipped);
    }

    [Fact]
    public async Task ACanceledOrderShowsCanceled()
    {
        await Order.Placed();
        await Order.Canceled();

        (await ProgressOfTheOrder()).ShouldBe(Progress.Canceled);
    }

    [Fact]
    public async Task AnOrderClosedUnpaidShowsClosedUnpaid()
    {
        await Order.Placed();
        await Order.Authorized(Order.PaymentId);
        await Order.StockReserved();
        await Order.Confirmed();
        await Order.Sent();
        await Order.PaymentFailed();
        await Order.ClosedUnpaid();

        (await ProgressOfTheOrder()).ShouldBe(Progress.ClosedUnpaid);
    }

    public ValueTask DisposeAsync() => store.DisposeAsync();

    private async Task<Progress> ProgressOfTheOrder() =>
        (await CustomerOrders.Of(Order.CustomerId, ct))[0].Progress;
}
