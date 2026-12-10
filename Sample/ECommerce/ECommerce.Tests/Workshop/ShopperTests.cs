using System.Text.Json;
using ECommerce.Shopper;
using ECommerce.Workshop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Ogooreck.API;
using Payments.Sandbox;
using Shipments.Sandbox;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Purchase.ShoppingCartRequests;
using static ECommerce.Tests.Workshop.WorkshopRequests;
using static Ogooreck.API.ApiSpecification;
using BackgroundShopper = ECommerce.Shopper.Shopper;

namespace ECommerce.Tests.Workshop;

[Trait("Category", "SkipCI")]
public abstract class ShopperTests(ECommerceApps apps): IAsyncLifetime
{
    protected readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    protected ShopApps Shop => apps.OnKafka;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() =>
        await Shop.Carts.Given().When(TheWorkshopRuns(Shop, null)).Then([], Ct);

    protected BackgroundShopper ShopperFor(Scenario? scenario) =>
        new(new ShopClient(GatewayClient(), Shop.Time.Clock), scenario, () => Shop.Time.Now,
            NullLogger.Instance);

    protected TestStep[] Shops(BackgroundShopper shopper, TimeSpan duration) =>
        Enumerable.Range(0, (int)duration.TotalSeconds)
            .SelectMany(_ => new[]
            {
                Shop.Time.Passes(TimeSpan.FromSeconds(1)),
                Action(step => shopper.RunDue(step.CancellationToken))
            })
            .ToArray();

    protected async Task<JsonElement> OrderOf(BackgroundShopper.Purchase purchase)
    {
        using var response = await GatewayClient()
            .GetAsync($"/customers/{purchase.CustomerId}/orders/{purchase.OrderTail}", Ct);
        response.StatusCode.ShouldBe(OK, $"The order of {purchase.Customer}");

        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement;
    }

    protected async Task<string> ProgressOf(BackgroundShopper.Purchase purchase) =>
        (await OrderOf(purchase)).GetProperty("progress").GetString()!;

    protected static IReadOnlyList<BackgroundShopper.Purchase> Settled(BackgroundShopper shopper)
    {
        var purchases = shopper.Purchases();

        return purchases.Take(Math.Max(0, purchases.Count - 3)).ToList();
    }

    protected static BackgroundShopper.Purchase PurchaseOf(BackgroundShopper shopper, string customer) =>
        shopper.Purchases().First(purchase => purchase.Customer == customer);

    private HttpClient GatewayClient() => new(apps.Gateway.Handler()) { BaseAddress = new Uri("http://shop") };

    public class WithoutAScenario(ECommerceApps apps): ShopperTests(apps)
    {
        [Fact]
        public async Task BackgroundCustomers_BuyAtTheSetRate()
        {
            var shopper = ShopperFor(null);

            await Shop.Carts.Given(Shops(shopper, TimeSpan.FromMinutes(10))).When(Action(_ => Task.CompletedTask))
                .Then([], Ct);

            shopper.Purchases().Count.ShouldBeInRange(30, 61);
            foreach (var purchase in Settled(shopper))
                (await ProgressOf(purchase)).ShouldBe(purchase.Goal switch
                {
                    BackgroundShopper.Goal.PackageSent => "Completed",
                    BackgroundShopper.Goal.CardDeclined => "AwaitingPayment",
                    BackgroundShopper.Goal.OutOfStockCanceled or BackgroundShopper.Goal.PackageRejected => "Canceled",
                    _ => "unexpected"
                }, $"Progress of {purchase.Customer}'s order, who wanted {purchase.Goal}");
            foreach (var goal in new[]
                     {
                         BackgroundShopper.Goal.CardDeclined, BackgroundShopper.Goal.OutOfStockCanceled,
                         BackgroundShopper.Goal.PackageRejected
                     })
                shopper.Purchases().Count(purchase => purchase.Goal == goal)
                    .ShouldBeInRange(1, shopper.Purchases().Count / 10, $"Purchases that end with {goal}");
        }

        [Fact]
        public async Task TheShopper_LeavesOtherCustomersPackagesAlone()
        {
            var customerId = Guid.NewGuid();
            var shopper = ShopperFor(null);

            await Shop.Carts.Given(
                    AddProductItem(customerId, DemoProducts.All()[0].Id, 1),
                    CheckOut(customerId, WeakETag(1)))
                .When(Action(_ => Task.CompletedTask))
                .Then([], Ct);
            await Shop.Carts.Given(Shops(shopper, TimeSpan.FromMinutes(3))).When(Action(_ => Task.CompletedTask))
                .Then([], Ct);

            shopper.Purchases().ShouldNotBeEmpty();
            Shop.Shipments.Services.GetRequiredService<SandboxWarehouse>().Packages()
                .Where(package => package.ShipmentId.Value.EndsWith($"{customerId}-1"))
                .ShouldAllBe(package => package.Status == SandboxWarehouse.Status.Waiting);
        }

        [Fact]
        public Task TheNamedCustomersLogin_IsOffWithoutAScenario() =>
            Shop.Carts.Given(TheWorkshopRuns(Shop, null))
                .When(LogInAsNamedCustomer("Ben"))
                .Then([ExpectResponse(NotFound)], Ct);
    }

    public class InCompensationAndDeadlines(ECommerceApps apps): ShopperTests(apps)
    {
        private static readonly Scenario Scenario = Scenarios.Named("compensation-and-deadlines");
        private static readonly Scenario.NamedCustomer Jan = Scenario.Customer("Jan")!;

        [Fact]
        public async Task ANamedCustomer_ShopsAtItsMoment()
        {
            var shopper = ShopperFor(Scenario);

            await Shop.Carts.Given([TheWorkshopRuns(Shop, Scenario.Name), .. Shops(shopper, Jan.Moment - TimeSpan.FromSeconds(5))])
                .When(Action(_ => Task.CompletedTask))
                .Then([], Ct);
            shopper.Purchases().Select(purchase => purchase.Customer).ShouldNotContain(customer =>
                customer == "Jan" || customer == "Jo" || customer == "Kim");

            await Shop.Carts.Given(Shops(shopper, TimeSpan.FromMinutes(3))).When(Action(_ => Task.CompletedTask))
                .Then([], Ct);
            var jansPurchase = PurchaseOf(shopper, "Jan");
            jansPurchase.CustomerId.ShouldBe(Jan.Id);
            (await ProgressOf(jansPurchase)).ShouldBe("Completed", "Jan pays again");
            (await ProgressOf(PurchaseOf(shopper, "Jo"))).ShouldBe("PaymentFailed", "Jo doesn't pay again");
            (await ProgressOf(PurchaseOf(shopper, "Kim"))).ShouldBe("Processing", "Nobody decides on Kim's package");
        }

        [Fact]
        public Task ANamedCustomer_LogsInWithItsFixedIdThroughTheNamedCustomersLogin() =>
            Shop.Carts.Given(TheWorkshopRuns(Shop, Scenario.Name))
                .When(LogInAsNamedCustomer("Jan"))
                .Then([ExpectResponse(SeeOther, RedirectsTo($"/shop/customers/{Jan.Id}/products"))], Ct);

        [Fact]
        public async Task OneFailedPurchase_DoesNotStopTheShopper()
        {
            var kim = Scenario.Customer("Kim")!;
            var shopper = ShopperFor(Scenario);

            await Shop.Carts.Given([
                    TheWorkshopRuns(Shop, Scenario.Name),
                    Action(_ =>
                    {
                        Shop.Payments.Services.GetRequiredService<SandboxPaymentGateway>()
                            .SwitchOnForCustomer(kim.Id.ToString(), SandboxPaymentGateway.Fault.Unreachable);
                        return Task.CompletedTask;
                    }),
                    ..Shops(shopper, TimeSpan.FromMinutes(4))
                ])
                .When(Action(_ => Task.CompletedTask))
                .Then([], Ct);

            PurchaseOf(shopper, "Kim").Failed.ShouldBeTrue();
            var afterKim = shopper.Purchases().SkipWhile(purchase => purchase.Customer != "Kim").Skip(1)
                .Where(purchase => purchase.Goal == BackgroundShopper.Goal.PackageSent).ToList();
            var progress = await Task.WhenAll(afterKim.Select(ProgressOf));
            progress.ShouldContain("Completed");
        }
    }

    public class InOrdering(ECommerceApps apps): ShopperTests(apps)
    {
        private static readonly Scenario Scenario = Scenarios.Named("ordering");

        private TestStep TheScenarioRunsWithoutItsBusFaults() =>
            Action(_ =>
            {
                foreach (var services in new[] { Shop.Carts.Services, Shop.Orders.Services, Shop.Payments.Services, Shop.Shipments.Services })
                    services.GetRequiredService<WorkshopScenario>().Runs(Scenario with { Faults = [] });
                return Task.CompletedTask;
            });

        [Fact]
        public async Task Ivy_CancelsHerOrderRightAfterCheckingOutAndDoesNotPay()
        {
            var shopper = ShopperFor(Scenario);

            await Shop.Carts.Given([TheScenarioRunsWithoutItsBusFaults(), .. Shops(shopper, TimeSpan.FromMinutes(3))])
                .When(Action(_ => Task.CompletedTask))
                .Then([], Ct);

            var ivysPurchase = PurchaseOf(shopper, "Ivy");
            ivysPurchase.Goal.ShouldBe(BackgroundShopper.Goal.CanceledRightAfterCheckout);
            (await ProgressOf(ivysPurchase)).ShouldBe("Canceled");
        }

        [Fact]
        public async Task IgorsPackage_IsSentAndDeliveredAtOnceAndHeBuysAgainEveryTwoMinutes()
        {
            var igor = Scenario.Customer("Igor")!;
            var shopper = ShopperFor(Scenario);

            await Shop.Carts.Given([TheScenarioRunsWithoutItsBusFaults(), .. Shops(shopper, igor.Moment + TimeSpan.FromMinutes(3))])
                .When(Action(_ => Task.CompletedTask))
                .Then([], Ct);

            var igorsPurchases = shopper.Purchases().Where(purchase => purchase.Customer == "Igor").ToList();
            igorsPurchases.Count.ShouldBe(2);
            igorsPurchases.ShouldAllBe(purchase =>
                purchase.Goal == BackgroundShopper.Goal.PackageSentAndDeliveredAtOnce);
            Shop.Shipments.Services.GetRequiredService<SandboxWarehouse>().Packages()
                .Single(package => package.ShipmentId.Value.Contains(igorsPurchases[0].OrderTail!))
                .Status.ShouldBe(SandboxWarehouse.Status.Delivered);
            (await ProgressOf(igorsPurchases[0])).ShouldBe("Completed");
        }
    }
}

public class ShopperWaitingTests
{
    private readonly CancellationToken ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task TimingOutWhileWaitingForTheShop_KeepsWaiting()
    {
        using var http = new HttpClient(new HangingHandler())
        {
            BaseAddress = new Uri("http://shop"),
            Timeout = TimeSpan.FromMilliseconds(50)
        };
        var shopper = new BackgroundShopper(new ShopClient(http, TimeProvider.System), null,
            () => DateTimeOffset.UtcNow, NullLogger.Instance);

        (await shopper.ShopAnswers(ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task StoppingWhileWaitingForTheShop_Cancels()
    {
        using var stopping = new CancellationTokenSource();
        using var http = new HttpClient(new HangingHandler())
        {
            BaseAddress = new Uri("http://shop"),
            Timeout = TimeSpan.FromSeconds(5)
        };
        var shopper = new BackgroundShopper(new ShopClient(http, TimeProvider.System), null,
            () => DateTimeOffset.UtcNow, NullLogger.Instance);

        stopping.Cancel();

        await Should.ThrowAsync<OperationCanceledException>(() => shopper.ShopAnswers(stopping.Token));
    }

    private sealed class HangingHandler: HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage();
        }
    }
}
