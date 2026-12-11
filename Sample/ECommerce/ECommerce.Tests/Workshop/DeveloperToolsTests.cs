using Core.Messaging;
using ECommerce.Workshop;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Workshop.WorkshopRequests;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests.Workshop;

[Trait("Category", "SkipCI")]
public abstract class DeveloperToolsTests(ECommerceApps apps): IAsyncLifetime
{
    protected readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    protected ShopApps Shop => apps.OnKafka;
    protected CartsApi Carts => apps.OnKafka.Carts;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await Carts.Given().When(TheWorkshopRuns(Shop, null)).Then([], Ct);
        if (Shop.Shipments.Services.GetService<IConsumersPerQueue>() is { ConsumersPerQueue: not 1 } consumers)
            await consumers.SwitchConsumersPerQueue(1, Ct);
    }

    protected static string Row(string label, bool on) => $"{label}</td><td>{(on ? "On" : "Off")}</td>";

    public class InDeliveryGuarantees(ECommerceApps apps): DeveloperToolsTests(apps)
    {
        private const string BrokerUnreachable = "The message broker is unreachable for 2 minutes";
        private const string EvasStockCheck = "The warehouse&#x27;s stock check fails for Eva";

        private const string FinnsTrackingNumbers =
            "The warehouse sends Finn&#x27;s packages with tracking numbers longer than 255 characters";

        private TestStep TheScenarioRuns() => TheWorkshopRuns(Shop, "delivery-guarantees");

        [Fact]
        public Task SwitchingTheBrokerOutageOn_FailsEveryPublishWithoutARestart() =>
            Carts.Given(TheScenarioRuns())
                .When(SwitchFault("broker-unreachable", true))
                .Then([
                    ExpectResponse(SeeOther, Satisfying(_ =>
                        Should.Throw<IOException>(() => Shop.Payments.Services.GetRequiredService<IMessageBus>()
                            .Publish([new object()], Ct))))
                ], Ct);

        [Fact]
        public Task SwitchingTheBrokerOutageOff_EndsItWithoutARestart() =>
            Carts.Given(TheScenarioRuns(), SwitchFault("broker-unreachable", true),
                    SwitchFault("broker-unreachable", false))
                .When(DeveloperToolsPage())
                .Then([ExpectResponse(OK, HtmlContaining(Row(BrokerUnreachable, false)))], Ct);

        [Fact]
        public Task SwitchingEvasStockCheckFaultOff_LetsHerStockCheckPassWithoutARestart() =>
            Carts.Given(TheScenarioRuns(), SwitchFault("eva-stock-check-fails", false))
                .When(DeveloperToolsPage())
                .Then([ExpectResponse(OK, HtmlContaining(Row(EvasStockCheck, false)))], Ct);

        [Fact]
        public Task SwitchingEvasStockCheckFaultOnAgain_FailsHerStockCheckWithoutARestart() =>
            Carts.Given(TheScenarioRuns(), SwitchFault("eva-stock-check-fails", false),
                    SwitchFault("eva-stock-check-fails", true))
                .When(DeveloperToolsPage())
                .Then([ExpectResponse(OK, HtmlContaining(Row(EvasStockCheck, true)))], Ct);

        [Fact]
        public Task SwitchingFinnsTrackingNumberFaultOn_MakesTheWarehouseSendThemWithoutARestart() =>
            Carts.Given(TheScenarioRuns(), SwitchFault("finn-too-long-tracking-numbers", true))
                .When(DeveloperToolsPage())
                .Then([ExpectResponse(OK, HtmlContaining(Row(FinnsTrackingNumbers, true)))], Ct);

        [Fact]
        public Task SwitchingFinnsTrackingNumberFaultOff_EndsItWithoutARestart() =>
            Carts.Given(TheScenarioRuns(), SwitchFault("finn-too-long-tracking-numbers", true),
                    SwitchFault("finn-too-long-tracking-numbers", false))
                .When(DeveloperToolsPage())
                .Then([ExpectResponse(OK, HtmlContaining(Row(FinnsTrackingNumbers, false)))], Ct);

        [Fact]
        public Task DeveloperToolsPage_NamesScenarioAndShowsActiveFaults() =>
            Carts.Given(TheScenarioRuns())
                .When(DeveloperToolsPage())
                .Then([
                    ExpectResponse(OK, HtmlContaining(
                        "delivery-guarantees",
                        Row(BrokerUnreachable, false),
                        Row(EvasStockCheck, true),
                        Row(FinnsTrackingNumbers, false),
                        "Switch off"))
                ], Ct);

        [Fact]
        public Task SwitchingAFaultTheScenarioDoesNotHave_IsNotFound() =>
            Carts.Given(TheScenarioRuns())
                .When(SwitchFault("ben-payment-answers", true))
                .Then([ExpectResponse(NotFound)], Ct);
    }

    public class InAnIncident(ECommerceApps apps): DeveloperToolsTests(apps)
    {
        [Fact]
        public Task DeveloperToolsPageForIncident_NamesNoExerciseAndOffersNoSwitch() =>
            Carts.Given(TheWorkshopRuns(Shop, "incident-03"))
                .When(DeveloperToolsPage())
                .Then([
                    ExpectResponse(OK,
                        HtmlContaining("incident-03"),
                        HtmlNotContaining(
                            "Two consumers per queue",
                            "delivery-guarantees",
                            "concurrency-and-consistency",
                            "Olga",
                            "order statuses",
                            "Switch on",
                            "Switch off"))
                ], Ct);

        [Fact]
        public Task LoggingInAsTheIncidentsNamedCustomer_GivesTheirFixedId() =>
            Carts.Given(TheWorkshopRuns(Shop, "incident-03"))
                .When(LogInAsNamedCustomer("Olga"))
                .Then([
                    ExpectResponse(SeeOther,
                        RedirectsTo("/shop/customers/6bc99d76-9846-45b1-8ed1-d133e64c4386/products"),
                        SetsCookie("customer", "6bc99d76-9846-45b1-8ed1-d133e64c4386"))
                ], Ct);

        [Fact]
        public Task LoggingInAsACustomerTheScenarioDoesNotName_IsNotFound() =>
            Carts.Given(TheWorkshopRuns(Shop, "incident-03"))
                .When(LogInAsNamedCustomer("Ben"))
                .Then([ExpectResponse(NotFound)], Ct);
    }

    public class WithoutAScenario(ECommerceApps apps): DeveloperToolsTests(apps)
    {
        [Fact]
        public Task DeveloperToolsPageWithoutScenario_SaysNoScenarioRunsAndOffersNoSwitch() =>
            Carts.Given(TheWorkshopRuns(Shop, null))
                .When(DeveloperToolsPage())
                .Then([
                    ExpectResponse(OK,
                        HtmlContaining("No scenario runs"),
                        HtmlNotContaining("Switch on", "Switch off", "Slow view"))
                ], Ct);

        [Fact]
        public Task TogglingSlowViewOutsideScenario_IsNotFound() =>
            Carts.Given(TheWorkshopRuns(Shop, null))
                .When(SwitchTheSlowView(true, Guid.NewGuid()))
                .Then([ExpectResponse(NotFound)], Ct);
    }

    public class InConcurrencyAndConsistency(ECommerceApps apps): DeveloperToolsTests(apps)
    {
        private readonly Guid customerId = Guid.NewGuid();

        private TestStep TheScenarioRuns() => TheWorkshopRuns(Shop, "concurrency-and-consistency");

        private bool SlowViewIsOnFor(Guid customer) =>
            Shop.SubscriptionFaults.IsOn(Scenarios.SlowOrderStatuses(customer.ToString(),
                Shop.Orders.Services.GetRequiredService<FaultTimings>().SlowWrite));

        [Fact]
        public Task SlowViewFault_AppliesOnlyToLoggedInCustomer() =>
            Carts.Given(TheScenarioRuns())
                .When(SwitchTheSlowView(true, customerId))
                .Then([
                    ExpectResponse(SeeOther, Satisfying(_ =>
                    {
                        SlowViewIsOnFor(customerId).ShouldBeTrue();
                        SlowViewIsOnFor(Guid.NewGuid()).ShouldBeFalse();
                    }))
                ], Ct);

        [Fact]
        public Task WithTheSlowViewOn_ThePageOffersToSwitchItOff() =>
            Carts.Given(TheScenarioRuns(), SwitchTheSlowView(true, customerId))
                .When(DeveloperToolsPage(customerId))
                .Then([ExpectResponse(OK, HtmlContaining("Switch off: Slow down my order statuses"))], Ct);

        [Fact]
        public Task SwitchingTheSlowViewOff_EndsItForTheCustomer() =>
            Carts.Given(TheScenarioRuns(), SwitchTheSlowView(true, customerId))
                .When(SwitchTheSlowView(false, customerId))
                .Then([ExpectResponse(SeeOther, Satisfying(_ => SlowViewIsOnFor(customerId).ShouldBeFalse()))],
                    Ct);

        [Fact]
        public Task VisitorNotLoggedIn_IsRedirectedToLoginToSlowView() =>
            Carts.Given(TheScenarioRuns())
                .When(SwitchTheSlowView(true))
                .Then([ExpectResponse(SeeOther, RedirectsTo("/shop/login"))], Ct);
    }

    public class InOrderingOnKafka(ECommerceApps apps): DeveloperToolsTests(apps)
    {
        private TestStep TheScenarioRuns() => TheWorkshopRuns(Shop, "ordering");

        private int ConsumersPerQueue => Shop.Shipments.Services.GetRequiredService<IConsumersPerQueue>().ConsumersPerQueue;

        [Fact]
        public Task DeveloperToolsPage_OffersTwoConsumersPerQueueOffAtStart() =>
            Carts.Given(TheScenarioRuns())
                .When(DeveloperToolsPage())
                .Then([
                    ExpectResponse(OK,
                        HtmlContaining("Two consumers per queue", "Switch on: Two consumers per queue"),
                        Satisfying(_ => ConsumersPerQueue.ShouldBe(1)))
                ], Ct);

        [Fact]
        public Task SwitchingTwoConsumersPerQueueOn_AnswersOnceEachQueueHasTwoConsumers() =>
            Carts.Given(TheScenarioRuns())
                .When(SwitchTwoConsumersPerQueue(true))
                .Then([ExpectResponse(SeeOther, Satisfying(_ => ConsumersPerQueue.ShouldBe(2)))], Ct);

        [Fact]
        public Task WithTwoConsumersPerQueue_ThePageOffersToSwitchThemOff() =>
            Carts.Given(TheScenarioRuns(), SwitchTwoConsumersPerQueue(true))
                .When(DeveloperToolsPage())
                .Then([ExpectResponse(OK, HtmlContaining("Switch off: Two consumers per queue"))], Ct);

        [Fact]
        public Task SwitchingTwoConsumersPerQueueOff_AnswersOnceEachQueueHasOneConsumer() =>
            Carts.Given(TheScenarioRuns(), SwitchTwoConsumersPerQueue(true))
                .When(SwitchTwoConsumersPerQueue(false))
                .Then([ExpectResponse(SeeOther, Satisfying(_ => ConsumersPerQueue.ShouldBe(1)))], Ct);
    }
}

[Trait("Category", "SkipCI")]
public class DeveloperToolsThroughTheGatewayTests(ECommerceApps apps)
{
    [Fact]
    public Task OpeningTheDeveloperToolsFromTheShopHeader_ShowsThePage() =>
        apps.Gateway.Given()
            .When(DeveloperToolsPage())
            .Then([ExpectResponse(OK, HtmlContaining("Developer tools"))], TestContext.Current.CancellationToken);
}
