using Ogooreck.API;
using Shouldly;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Purchase.OrderRequests;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests.Workshop;

public static class IncidentScenarioTests
{
    public abstract class IncidentSpecification(ECommerceApps apps, string scenario): ScenarioSpecification(apps)
    {
        protected TestStep WorkshopRuns => TheWorkshopRuns(scenario);

        protected Task<Purchase> NamedCustomersPurchase() =>
            PurchaseOf(ECommerce.Workshop.Scenarios.Named(scenario).Customers[0]);
    }

    public class Incident01(ECommerceApps apps): IncidentSpecification(apps, "incident-01")
    {
        [Fact]
        public async Task MiasPaymentAnswers_HaveNoTraceparentButKeepTheirIds()
        {
            var miasPurchase = await NamedCustomersPurchase();

            await Payments.Given([WorkshopRuns, .. WaitingForThePayment(miasPurchase)])
                .When(PayOnTheCheckoutPage(miasPurchase.PaymentId))
                .Then([], Ct);

            var answers = RecordsAbout("payments-responses", miasPurchase.PaymentId.Tail);
            answers.ShouldNotBeEmpty();
            answers.ShouldAllBe(answer =>
                Header(answer, "traceparent") == null &&
                Header(answer, "correlationId") != null &&
                Header(answer, "customerId") == miasPurchase.CustomerId.ToString());
        }
    }

    public class Incident02(ECommerceApps apps): IncidentSpecification(apps, "incident-02")
    {
        [Fact]
        public async Task NoahsAuthorization_IsHandledTwiceWithOneMessageId()
        {
            var noahsPurchase = await NamedCustomersPurchase();

            await Shipments.Given([WorkshopRuns, .. Paid(noahsPurchase)])
                .When(SendPackage(noahsPurchase))
                .Then([], Ct);

            var deliveries = Handlings(noahsPurchase, "PaymentAuthorized", "orders-payments-responses")
                .Select(span => Attribute(span, "messaging.message.id")).ToList();
            deliveries.Count.ShouldBe(2);
            deliveries[0].ShouldBe(deliveries[1]);
            (await EventsOf(noahsPurchase, "PaymentCaptured")).Count.ShouldBe(1);
        }
    }

    public class Incident03(ECommerceApps apps): IncidentSpecification(apps, "incident-03")
    {
        [Fact]
        public async Task OlgasPackage_IsDeadLetteredByTheOrderStatusesWithTheDatabasesReason()
        {
            var olgasPurchase = await NamedCustomersPurchase();

            await Shipments.Given([WorkshopRuns, .. Paid(olgasPurchase)])
                .When(SendPackage(olgasPurchase))
                .Then([], Ct);

            (await DeadLettersOf("order-statuses")).ShouldContain(deadLetter =>
                ((string)deadLetter["data"]!).Contains(olgasPurchase.OrderStream) &&
                ((string)deadLetter["data"]!).Contains("value too long for type character varying(255)"));
        }

        [Fact]
        public async Task AnotherCustomersOrderPage_StaysUpToDateAfterOlgasPackage()
        {
            var olgasPurchase = await NamedCustomersPurchase();
            var laterPurchase = AnotherCustomersPurchase();

            await Shipments.Given([WorkshopRuns, .. Paid(olgasPurchase), .. CheckedOut(laterPurchase)])
                .When(SendPackage(olgasPurchase))
                .Then([], Ct);
            (await DeadLettersOf("order-statuses")).ShouldNotBeEmpty();

            await Orders.Given()
                .When(GetOrderStatus(laterPurchase.CustomerId, laterPurchase.OrderId))
                .Then([ExpectResponse(OK)], Ct);
        }
    }

    public class Incident04(ECommerceApps apps): IncidentSpecification(apps, "incident-04")
    {
        [Fact]
        public async Task PiasOrderPage_Answers503WhileHerViewFallsBehind()
        {
            var pia = await NamedCustomersPurchase();

            await OrdersNotWaitingForTheirStatuses.Given([WorkshopRuns, .. CheckedOut(pia)])
                .When(Attempt(GetOrderStatus(pia.CustomerId, pia.OrderId)))
                .Then([ExpectResponse(ServiceUnavailable, Headers(("Retry-After", "1")))], Ct);
        }

        [Fact]
        public async Task PiasOrder_IsAnsweredOnceHerViewHasCaughtUp()
        {
            var pia = await NamedCustomersPurchase();

            await Orders.Given([WorkshopRuns, .. CheckedOut(pia), Time.Passes(Timings.SlowWrite)])
                .When(GetOrderStatus(pia.CustomerId, pia.OrderId))
                .Then([ExpectResponse(OK)], Ct);
        }
    }

    public class Incident05(ECommerceApps apps): IncidentSpecification(apps, "incident-05")
    {
        [Fact]
        public async Task QuinnsPackage_LeftButTheCaptureWasRefused()
        {
            var quinnsPurchase = await NamedCustomersPurchase();

            await Shipments.Given([WorkshopRuns, .. Paid(quinnsPurchase)])
                .When(SendPackage(quinnsPurchase))
                .Then([], Ct);

            (await EventsOf(quinnsPurchase, "PackageWasSent")).Count.ShouldBe(1);
            (await EventsOf(quinnsPurchase, "PaymentCaptureFailed")).Count.ShouldBe(1);
            (await EventsOf(quinnsPurchase, "PaymentCaptured")).ShouldBeEmpty();
            (await EventsOf(quinnsPurchase, "OrderCompleted")).ShouldBeEmpty();
        }
    }

    public class Incident06(ECommerceApps apps): IncidentSpecification(apps, "incident-06")
    {
        [Fact]
        public async Task LeasRevenue_IsCountedOnce()
        {
            var leasPurchase = await NamedCustomersPurchase();

            await Shipments.Given([WorkshopRuns, .. Paid(leasPurchase)])
                .When(SendPackage(leasPurchase))
                .Then([ExpectMetric("ecommerce.order.revenue", new Dictionary<string, string>(), 1)], Ct);

            (await EventsOf(leasPurchase, "OrderCompleted")).Count.ShouldBe(1);
        }

        [Fact]
        public async Task LeasOrderStatus_IsRightAndTheOrderStatusesMovedPastHerCapture()
        {
            var leasPurchase = await NamedCustomersPurchase();

            await Shipments.Given([WorkshopRuns, .. Paid(leasPurchase)])
                .When(SendPackage(leasPurchase))
                .Then([], Ct);

            var orders = SchemaOf(Orders.Services);
            (await Stored(
                    $"select coalesce(data->>'Progress', data->>'progress') as progress from {orders}.mt_doc_orderstatusdocument where id = $1",
                    leasPurchase.OrderStream))
                .ShouldHaveSingleItem()["progress"].ShouldBe("Completed");
            var captured = (await StreamOf(leasPurchase.OrderStream))
                .Last(@event => @event.Type == "OrderPaymentCaptured").SeqId;
            (await CheckpointsOf(Orders.Services))["order-statuses:All"].ShouldBeGreaterThanOrEqualTo(captured);
        }

        [Fact]
        public async Task OrderStatusesSubscription_FailsOnceWithPostgresSerializationFailureAndContinues()
        {
            var leasPurchase = await NamedCustomersPurchase();

            await Shipments.Given([WorkshopRuns, .. Paid(leasPurchase)])
                .When(SendPackage(leasPurchase))
                .Then([], Ct);

            var failures = FailedSpans.SelectMany(ExceptionsOf)
                .Where(exception =>
                    exception.Contains("could not serialize access due to read/write dependencies among transactions"))
                .ToList();
            failures.ShouldHaveSingleItem().ShouldNotContain("Faults");
        }
    }
}
