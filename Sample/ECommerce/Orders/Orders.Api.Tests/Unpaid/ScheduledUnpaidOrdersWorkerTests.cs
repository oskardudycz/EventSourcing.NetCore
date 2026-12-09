using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Orders.Api.Tests.CustomerOrders;
using Orders.Messaging;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Orders.Api.Tests.CustomerOrders.OrderRequests;
using PaymentId = Orders.Api.Tests.CustomerOrders.PaymentId;

namespace Orders.Api.Tests.Unpaid;

public class ScheduledUnpaidOrdersWorkerTests: IAsyncDisposable
{
    private static readonly TimeSpan PaymentTerms = TimeSpan.FromDays(7);

    private readonly FakeTimeProvider clock = new();
    private readonly OrdersApi api;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly ShoppingCartId cartId;
    private readonly OrderId orderId;
    private readonly PaymentId paymentId;

    public ScheduledUnpaidOrdersWorkerTests()
    {
        api = OrdersApi.WithScheduledWorkers(clock);
        cartId = ShoppingCartId.Of(customerId, 1);
        orderId = OrderId.DerivedFrom(cartId.Value);
        paymentId = PaymentId.DerivedFrom(orderId.Value);
    }

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Fact]
    public Task AnOrderLeftUnpaidAfterAFailedPayment_IsCanceledOnTheWorkersOwnSchedule() =>
        api.Given(
                Publish(new ShoppingCartCheckedOut(
                    cartId.Value,
                    customerId,
                    [new ShoppingCartCheckedOut.PricedProductItem(new ShoppingCartCheckedOut.ProductItem(Guid.NewGuid(), 1), 100)],
                    100,
                    clock.GetUtcNow())),
                Publish(new PaymentFailed(orderId.Value, paymentId.Value, clock.GetUtcNow())),
                Action(_ =>
                {
                    clock.Advance(PaymentTerms);
                    return Task.CompletedTask;
                }))
            .When(Eventually(GetOrderStatus(customerId, orderId)))
            .Then([ExpectResponse(OK, Body(new { progress = "Canceled" }))], ct);

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:01:00")]
    public void StartingWithScheduledWorkersAndNoPositiveInterval_FailsNamingTheSetting(string interval)
    {
        using var factory = new OrdersApplicationFactory(clock, scheduledWorkers: true, workersInterval: interval);

        Should.Throw<OptionsValidationException>(() => factory.CreateClient())
            .Message.ShouldContain("Workers:Interval");
    }
}
