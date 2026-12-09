using System.Net;
using System.Net.Http.Json;
using Ogooreck.API;
using Orders.Api.Tests.CustomerOrders;
using Orders.Messaging;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static Ogooreck.API.ApiSpecification;
using static Orders.Api.Tests.CustomerOrders.OrderRequests;
using PaymentId = Orders.Api.Tests.CustomerOrders.PaymentId;

namespace Orders.Api.Tests.Payments;

public class PayingNowThroughPaymentsTests: IAsyncDisposable
{
    private static readonly Uri ProvidersPage = new("https://provider.example/checkout/session-1");

    private readonly StubPayments payments = new();
    private readonly OrdersApi api;
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    private readonly Guid customerId = Guid.NewGuid();
    private readonly OrderId orderId;
    private readonly PaymentId paymentId;
    private readonly TestStep placedOrder;

    public PayingNowThroughPaymentsTests()
    {
        api = OrdersApi.WithPayments(payments);
        var cartId = ShoppingCartId.Of(customerId, 1);
        orderId = OrderId.DerivedFrom(cartId.Value);
        paymentId = PaymentId.DerivedFrom(orderId.Value);
        placedOrder = Publish(new ShoppingCartCheckedOut(
            cartId.Value,
            customerId,
            [new ShoppingCartCheckedOut.PricedProductItem(new ShoppingCartCheckedOut.ProductItem(Guid.NewGuid(), 1), 100)],
            100,
            TimeProvider.System.GetUtcNow()));
    }

    public ValueTask DisposeAsync() => api.DisposeAsync();

    [Theory]
    [InlineData(ServiceUnavailable)]
    [InlineData(GatewayTimeout)]
    public async Task PayNow_Succeeds_WithSeeOtherToTheProvidersPage_AfterPaymentsWasBrieflyUnavailable(
        HttpStatusCode unavailable)
    {
        payments.Answer(paymentId.Tail, () => Status(unavailable), OpenedSession);

        await api.Given(placedOrder)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectResponse(SeeOther, Location(ProvidersPage.ToString()))], ct);

        payments.CallsFor(paymentId.Tail).ShouldBe(2);
    }

    [Fact]
    public async Task PayNow_Succeeds_WithSeeOtherToTheProvidersPage_AfterPaymentsWasUnreachableOnce()
    {
        payments.Answer(paymentId.Tail, Unreachable, OpenedSession);

        await api.Given(placedOrder)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectResponse(SeeOther, Location(ProvidersPage.ToString()))], ct);

        payments.CallsFor(paymentId.Tail).ShouldBe(2);
    }

    [Fact]
    public async Task PayNow_Fails_WithBadGateway_AfterThreeAttempts_WhenPaymentsStaysUnavailable()
    {
        payments.Answer(paymentId.Tail, () => Status(ServiceUnavailable));

        await api.Given(placedOrder)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectError(BadGateway)], ct);

        payments.CallsFor(paymentId.Tail).ShouldBe(3);
    }

    [Fact]
    public async Task PayNow_Fails_WithBadGateway_AfterThreeAttempts_WhenPaymentsStaysUnreachable()
    {
        payments.Answer(paymentId.Tail, Unreachable);

        await api.Given(placedOrder)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectError(BadGateway, new { detail = "Payments is unreachable: Connection refused" })], ct);

        payments.CallsFor(paymentId.Tail).ShouldBe(3);
    }

    [Theory]
    [InlineData(BadGateway)]
    [InlineData(InternalServerError)]
    public async Task PayNow_Fails_WithBadGatewayWithoutRetrying_WhenPaymentsFails(HttpStatusCode failure)
    {
        payments.Answer(paymentId.Tail, () => Problem(failure, "The provider refused the session"));

        await api.Given(placedOrder)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectError(BadGateway, new { detail = "The provider refused the session" })], ct);

        payments.CallsFor(paymentId.Tail).ShouldBe(1);
    }

    [Theory]
    [InlineData(NotFound)]
    [InlineData(Conflict)]
    public async Task PayNow_Fails_WithPaymentsStatusAndDetailWithoutRetrying_WhenPaymentsRejectsTheSession(
        HttpStatusCode rejection)
    {
        payments.Answer(paymentId.Tail, () => Problem(rejection, "Payment cannot open a session"));

        await api.Given(placedOrder)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectError(rejection, new { detail = "Payment cannot open a session" })], ct);

        payments.CallsFor(paymentId.Tail).ShouldBe(1);
    }

    [Fact]
    public Task PayNow_Fails_WithConflictAndTheReason_WhenPaymentsRejectsWithoutDetails()
    {
        payments.Answer(paymentId.Tail, () => Status(Conflict));

        return api.Given(placedOrder)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectError(Conflict, new { detail = "Conflict" })], ct);
    }

    [Fact]
    public Task PayNow_Fails_WithBadGateway_WhenPaymentsAnswersWithAnUnreadableSession()
    {
        payments.Answer(paymentId.Tail, () => new HttpResponseMessage(OK) { Content = new StringContent("not a session") });

        return api.Given(placedOrder)
            .When(PayNow(customerId, orderId, paymentId))
            .Then([ExpectError(BadGateway)], ct);
    }

    private static HttpResponseMessage OpenedSession() =>
        new(OK) { Content = JsonContent.Create(new { url = ProvidersPage, expiresAt = DateTimeOffset.UtcNow.AddMinutes(30) }) };

    private static HttpResponseMessage Unreachable() =>
        throw new HttpRequestException("Connection refused");

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status);

    private static HttpResponseMessage Problem(HttpStatusCode status, string detail) =>
        new(status) { Content = JsonContent.Create(new { status = (int)status, detail }, mediaType: new("application/problem+json")) };
}
