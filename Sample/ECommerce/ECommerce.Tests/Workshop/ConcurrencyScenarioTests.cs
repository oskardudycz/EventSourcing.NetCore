using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Purchase.OrderRequests;
using static ECommerce.Tests.Purchase.ShoppingCartRequests;
using static Ogooreck.API.ApiSpecification;
using ShoppingCartRequests = ECommerce.Tests.Purchase.ShoppingCartRequests;

namespace ECommerce.Tests.Workshop;

public class ConcurrencyScenarioTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    private const string Conflicts = "eventdriven.eventstore.append.count";

    private static readonly Dictionary<string, string> Conflict =
        new() { ["eventdriven.eventstore.append.status"] = "conflict" };

    private readonly Guid shoes = Guid.NewGuid();
    private readonly Guid shirt = Guid.NewGuid();
    private readonly Guid ida = Guid.NewGuid();

    private TestStep WorkshopRuns => TheWorkshopRuns("concurrency-and-consistency");

    [Fact]
    public Task TwoTabs_ShowTheChangedCartMessage() =>
        Carts.Given(
                WorkshopRuns,
                AsIda(AddProductItem(ida, shoes, 1)),
                AsIda(AddProductItem(ida, shirt, 1)),
                RemoveFromCartOnPage(ida, shoes, 1, 2),
                CheckOutOnPage(ida, 2))
            .When(Get($"/shop/customers/{ida}/cart", WithIdasCookie(sendCookies: true)))
            .Then([ExpectResponse(OK, HtmlContaining("Your cart has changed. Check it and try again."))], Ct);

    [Fact]
    public Task ACheckoutOnAnOldCartVersion_CountsOnAppendConflicts()
    {
        var customerId = Guid.NewGuid();

        return Carts.Given(
                WorkshopRuns,
                AddProductItem(customerId, shoes, 1),
                AddProductItem(customerId, shirt, 1),
                RemoveFromCartOnPage(customerId, shoes, 1, 2))
            .When(CheckOutOnPage(customerId, 2))
            .Then([
                ExpectResponse(Found, RedirectsTo($"/shop/customers/{customerId}/cart")),
                ExpectMetric(Conflicts, Conflict, 1)
            ], Ct);
    }

    [Fact]
    public async Task AnAppendConflict_LeavesNoGapInTheGlobalPosition()
    {
        var customerId = Guid.NewGuid();
        long positionBefore = 0;

        await Carts.Given(
                WorkshopRuns,
                AddProductItem(customerId, shoes, 1),
                AddProductItem(customerId, shirt, 1),
                RemoveFromCartOnPage(customerId, shoes, 1, 2),
                Action(async _ => positionBefore = await LastGlobalPosition()))
            .When(CheckOutOnPage(customerId, 2))
            .Then([], Ct);

        (await LastGlobalPosition()).ShouldBe(positionBefore);
    }

    [Fact]
    public Task AnOldIfMatch_Answers412()
    {
        var customerId = Guid.NewGuid();

        return Carts.Given(WorkshopRuns, AddProductItem(customerId, shoes, 1), AddProductItem(customerId, shirt, 1))
            .When(ShoppingCartRequests.CheckOut(customerId, WeakETag(1)))
            .Then([ExpectResponse(PreconditionFailed)], Ct);
    }

    [Fact]
    public Task TheCartsETag_ShowsTheCurrentVersion()
    {
        var customerId = Guid.NewGuid();

        return Carts.Given(WorkshopRuns, AddProductItem(customerId, shoes, 1), AddProductItem(customerId, shirt, 1))
            .When(Get($"/customers/{customerId}/shopping-carts/current"))
            .Then([ExpectResponse(OK, ETag(WeakETag(2)))], Ct);
    }

    [Fact]
    public Task AViewThatIsBehind_Answers503WithRetryAfter() =>
        OrdersNotWaitingForTheirStatuses.Given(IdaCheckedOutWithTheSlowViewOn())
            .When(Attempt(GetOrderStatus(ida, OrderOf(ida))))
            .Then([ExpectResponse(ServiceUnavailable, Headers(("Retry-After", "1")))], Ct);

    [Fact]
    public async Task TheOrder_IsAnsweredOnceTheViewHasCaughtUp()
    {
        await OrdersNotWaitingForTheirStatuses.Given(IdaCheckedOutWithTheSlowViewOn())
            .When(Time.Passes(Timings.SlowWrite))
            .Then([], Ct);

        (await EventsOf(new Purchase(ida), "OrderPlaced")).Count.ShouldBe(1);
    }

    [Fact]
    public Task TheCaughtUpOrder_CarriesAnETag() =>
        Orders.Given([.. IdaCheckedOutWithTheSlowViewOn(), Time.Passes(Timings.SlowWrite)])
            .When(GetOrderStatus(ida, OrderOf(ida)))
            .Then([ExpectResponse(OK, Satisfying(response => response.Headers.ETag.ShouldNotBeNull()))], Ct);

    [Fact]
    public async Task AnUnchangedOrder_Answers304WithTheSameETag()
    {
        string? seenETag = null;

        await Orders.Given([.. IdaCheckedOutWithTheSlowViewOn(), Time.Passes(Timings.SlowWrite)])
            .When(GetOrderStatus(ida, OrderOf(ida)))
            .Then([ExpectResponse(OK, Satisfying(response => seenETag = response.Headers.ETag!.ToString()))], Ct);

        await Orders.Given()
            .When(Get($"/customers/{ida}/orders/{OrderOf(ida).Tail}",
                new RequestOptions { Headers = [("If-None-Match", seenETag!)] }))
            .Then([ExpectResponse(NotModified)], Ct);
    }

    [Fact]
    public Task TheOrderPage_SaysTheOrderIsBeingPlacedAndAsksAgainByItself() =>
        OrdersNotWaitingForTheirStatuses.Given(IdaCheckedOutWithTheSlowViewOn())
            .When(OrderPage(ida, OrderOf(ida)))
            .Then([ExpectResponse(OK, HtmlContaining("Your order is being placed", "hx-trigger=\"every 1s\""))], Ct);

    [Fact]
    public Task AnotherCustomersOrder_IsNotPlacedWhileIdasWriteIsHeld()
    {
        var otherPurchase = AnotherCustomersPurchase();

        return OrdersNotWaitingForTheirStatuses.Given([
                .. IdaWithTheSlowViewOn(), .. Cart(otherPurchase), IdasCheckout(), On(Carts, CheckOut(otherPurchase))
            ])
            .When(Attempt(GetOrderStatus(otherPurchase.CustomerId, otherPurchase.OrderId)))
            .Then([ExpectResponse(ServiceUnavailable)], Ct);
    }

    [Fact]
    public async Task AnotherCustomersOrder_IsPlacedOnceIdasHeldWriteIsReleased()
    {
        var otherPurchase = AnotherCustomersPurchase();

        await OrdersNotWaitingForTheirStatuses.Given([
                .. IdaWithTheSlowViewOn(), .. Cart(otherPurchase), IdasCheckout(), On(Carts, CheckOut(otherPurchase))
            ])
            .When(Time.Passes(Timings.SlowWrite))
            .Then([], Ct);

        (await EventsOf(otherPurchase, "OrderPlaced")).Count.ShouldBe(1);
    }

    [Fact]
    public Task ThePage_OffersOnlyTheSlowView() =>
        Carts.Given(WorkshopRuns)
            .When(WorkshopRequests.DeveloperToolsPage(ida))
            .Then([
                ExpectResponse(OK, HtmlContaining("Slow view"),
                    HtmlNotContaining("Two consumers per queue", "Switch on: Two consumers per queue"))
            ], Ct);

    private TestStep[] IdaCheckedOutWithTheSlowViewOn() => [.. IdaWithTheSlowViewOn(), IdasCheckout()];

    private TestStep[] IdaWithTheSlowViewOn() =>
    [
        WorkshopRuns,
        On(Carts, AsIda(AddProductItem(ida, shoes, 1))),
        On(Carts, AsIda(AddProductItem(ida, shirt, 1))),
        On(Carts, WorkshopRequests.SwitchTheSlowView(true, ida))
    ];

    private TestStep IdasCheckout() => On(Carts, ShoppingCartRequests.CheckOut(ida, WeakETag(2)));

    private static Orders.Messaging.OrderId OrderOf(Guid customerId) => new Purchase(customerId).OrderId;

    private static TestStep AsIda(TestStep step) => step;

    private RequestOptions WithIdasCookie(bool sendCookies = false) =>
        new() { Headers = [("Cookie", $"customer={ida}:Ida")], SendCookies = sendCookies };

    private static TestStep RemoveFromCartOnPage(Guid customerId, Guid productId, int quantity, long version) =>
        Post($"/shop/customers/{customerId}/cart/items/{productId}/remove",
            new FormUrlEncodedContent([
                new KeyValuePair<string, string>("quantity", quantity.ToString()),
                new KeyValuePair<string, string>("version", version.ToString())
            ]), new RequestOptions { SendCookies = true });

    private static TestStep CheckOutOnPage(Guid customerId, long version) =>
        Post($"/shop/customers/{customerId}/cart/checkout",
            new FormUrlEncodedContent([new KeyValuePair<string, string>("version", version.ToString())]),
            new RequestOptions { SendCookies = true });

    private async Task<long> LastGlobalPosition() =>
        await Scalar<long>($"select last_value from {SchemaOf(Carts.Services)}.mt_events_sequence");
}
