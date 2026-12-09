using ECommerce.Workshop;
using Marten.Exceptions;
using Npgsql;
using Orders.CustomerOrders;
using Orders.OrderStatuses;
using Shouldly;
using Xunit;
using static ECommerce.Workshop.DatabaseFaults.Fault;
using static Orders.CustomerOrders.OrderAction;
using static Orders.OrderStatuses.OrderStatusDocument;

namespace Orders.Api.Tests.Views;

public class OrderStatusesTests(TestPostgres postgres): IAsyncDisposable
{
    private readonly OrdersStore store = new(postgres);
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private OrderViewsFixture Order => field ??= new OrderViewsFixture(store);
    private Orders.OrderStatuses.OrderStatuses OrderStatuses => new(store.Store);

    [Fact]
    public async Task APlacedOrderCanBePaidNowWithItsFirstPaymentOrCanceled()
    {
        await Order.Placed();

        var status = await Status();

        status.CustomerId.ShouldBe(Order.CustomerId);
        status.ProductItems.ShouldBe(Order.ProductItems);
        status.TotalPrice.ShouldBe(100);
        status.Progress.ShouldBe(Progress.AwaitingPayment);
        status.PaymentId.ShouldBe(Order.PaymentId);
        status.Actions.ShouldBe([PayNow, CancelOrder]);
    }

    [Fact]
    public async Task AnUnpaidOrderBeforeConfirmationCanBePaidAgainOrCanceled()
    {
        await Order.Placed();
        await Order.StockReserved();
        await Order.PaymentFailed();

        (await Status()).Progress.ShouldBe(Progress.PaymentFailed);
        (await Status()).Actions.ShouldBe([RetryPayment, CancelOrder]);
    }

    [Fact]
    public async Task ARetriedPaymentCanBePaidNowUnderItsOwnId()
    {
        await Order.Placed();
        await Order.StockReserved();
        await Order.PaymentFailed();
        await Order.Retried();

        (await Status()).PaymentId.ShouldBe(Order.RetriedPaymentId);
        (await Status()).Actions.ShouldBe([PayNow, CancelOrder]);
    }

    [Fact]
    public async Task AConfirmedOrderOffersNothing()
    {
        await Order.Placed();
        await Order.Authorized(Order.PaymentId);
        await Order.StockReserved();
        await Order.Confirmed();

        (await Status()).Progress.ShouldBe(Progress.Processing);
        (await Status()).Actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task AShippedOrderShowsTheCarrierAndTheTrackingNumber()
    {
        await Order.Placed();
        await Order.Authorized(Order.PaymentId);
        await Order.StockReserved();
        await Order.Confirmed();
        await Order.Sent();

        var status = await Status();
        status.Progress.ShouldBe(Progress.Shipped);
        status.Carrier.ShouldBe("UPS");
        status.TrackingNumber.ShouldBe("1Z999AA10123456784");
        status.Actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task AShippedOrderWhosePaymentFailedCanBePaidAgainButNotCanceled()
    {
        await Order.Placed();
        await Order.Authorized(Order.PaymentId);
        await Order.StockReserved();
        await Order.Confirmed();
        await Order.Sent();
        await Order.PaymentFailed();

        (await Status()).Actions.ShouldBe([RetryPayment]);
    }

    [Fact]
    public async Task AnOrderWhoseStockFailedCanStillBeCanceledButNotPaid()
    {
        await Order.Placed();
        await Order.ShipmentFailed();

        (await Status()).Actions.ShouldBe([CancelOrder]);
    }

    [Fact]
    public async Task ACompletedOrderOffersNothing()
    {
        await Order.Placed();
        await Order.Authorized(Order.PaymentId);
        await Order.StockReserved();
        await Order.Confirmed();
        await Order.Sent();
        await Order.Captured();
        await Order.Completed();

        (await Status()).Progress.ShouldBe(Progress.Completed);
        (await Status()).Actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task ACanceledOrderOffersNothing()
    {
        await Order.Placed();
        await Order.Canceled();

        (await Status()).Progress.ShouldBe(Progress.Canceled);
        (await Status()).Actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task APackageWhoseTrackingNumberTheViewCannotHold_IsSetAsideWhileTheLaterEventsReachTheStatus()
    {
        await Order.Placed();
        await Order.Authorized(Order.PaymentId);
        await Order.StockReserved();
        await Order.Confirmed();
        await Order.Sent(new string('1', 313));
        await Order.Captured();
        await Order.Completed();

        var status = await Status();
        status.Progress.ShouldBe(Progress.Completed);
        status.TrackingNumber.ShouldBeNull();
        (await store.DeadLetters("order-statuses", Messaging.OrderFacade.MapToStreamId(Order.OrderId), ct)).ShouldHaveSingleItem()
            .ExceptionType.ShouldBe(nameof(MartenCommandException));
    }

    [Fact]
    public async Task ACapturedPaymentWhoseCommitTheDatabaseRefusesOnce_ReachesTheStatusWithoutADeadLetter()
    {
        await Order.Placed();
        await Order.Authorized(Order.PaymentId);
        await Status();
        await using var database = NpgsqlDataSource.Create(postgres.ConnectionString);
        var faults = new DatabaseFaults(database, store.Store.Options.Schema.For<OrderStatusDocument>());
        faults.SwitchOnForCustomer(Order.CustomerId.ToString(), CommitOfTheCapturedPaymentInTheOrderStatusFailsOnce);

        await Order.Captured();

        (await Status()).Payment.ShouldBe(PaymentStage.Captured);
        (await store.DeadLetters("order-statuses", Messaging.OrderFacade.MapToStreamId(Order.OrderId), ct)).ShouldBeEmpty();
    }

    public ValueTask DisposeAsync() => store.DisposeAsync();

    private async Task<OrderStatusDocument> Status()
    {
        await store.WaitForViews(ct);
        return (await OrderStatuses.Get(Order.OrderId, ct)).ShouldNotBeNull();
    }
}
