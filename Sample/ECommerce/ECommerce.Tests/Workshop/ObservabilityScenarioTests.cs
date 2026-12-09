using System.Diagnostics;
using Ogooreck.API;
using Shouldly;
using Xunit;

namespace ECommerce.Tests.Workshop;

public class ObservabilityScenarioTests(ECommerceApps apps): ScenarioSpecification(apps)
{
    private const string OrdersPaymentsResponses = "orders-payments-responses";

    private static readonly ECommerce.Workshop.Scenario.NamedCustomer Ben = Customer("observability", "Ben");

    private static readonly string[] CheckOutEvents =
        ["ShoppingCartCheckedOut", "OrderPlaced", "PaymentAuthorizationRequested", "StockReserved"];

    private static readonly string[] FlowStarts = ["ShoppingCartCheckedOut", "CheckoutSessionCreated"];

    private static readonly Dictionary<string, string> CausedByTheHandlingOf = new()
    {
        ["OrderPlaced"] = "PlaceOrder",
        ["PaymentAuthorizationRequested"] = "AuthorizePayment",
        ["StockReserved"] = "ReserveStock",
        ["OrderStockReserved"] = "RecordOrderStockReservation",
        ["PaymentAuthorized"] = "ConfirmPaymentAuthorization",
        ["OrderPaymentAuthorized"] = "RecordOrderPaymentAuthorization",
        ["OrderConfirmed"] = "RecordOrderPaymentAuthorization",
        ["FulfillmentRequested"] = "RequestFulfillment",
        ["PackageWasSent"] = "ConfirmPackageSent",
        ["OrderPackageSent"] = "RecordOrderPackageSent",
        ["OrderPaymentDue"] = "RecordOrderPackageSent",
        ["PaymentCaptureRequested"] = "CapturePayment",
        ["PaymentCaptured"] = "ConfirmPaymentCapture",
        ["OrderPaymentCaptured"] = "RecordOrderPaymentCapture",
        ["OrderCompleted"] = "RecordOrderPaymentCapture"
    };

    private TestStep WorkshopRuns => TheWorkshopRuns("observability");

    [Fact]
    public async Task APurchase_HasTwoCorrelationIdsAndAChainOfCausation()
    {
        var purchase = AnotherCustomersPurchase();

        await Shipments.Given([WorkshopRuns, .. Paid(purchase)])
            .When(SendPackage(purchase))
            .Then([], Ct);

        var events = (await EventsOf(purchase)).Where(@event => @event.Type != "ProductItemAddedToShoppingCart")
            .ToList();
        var checkOut = CorrelationIdOf(events, "ShoppingCartCheckedOut");
        var payNow = CorrelationIdOf(events, "CheckoutSessionCreated");
        var handlings = Spans.Where(span => Attribute(span, "messaging.message.id") != null).ToList();

        events.Select(@event => @event.CorrelationId).Distinct()
            .ShouldBe([checkOut, payNow], ignoreOrder: true, $"correlation ids of {Describe(events)}");
        var checkOutFlow = events.Where(@event => CheckOutEvents.Contains(@event.Type)).ToList();
        checkOutFlow.Count.ShouldBe(CheckOutEvents.Length);
        checkOutFlow.ShouldAllBe(@event => @event.CorrelationId == checkOut);
        CorrelationIdOf(events, "PaymentAuthorized").ShouldBe(payNow);
        var starts = events.Where(@event => FlowStarts.Contains(@event.Type)).ToList();
        starts.Count.ShouldBe(FlowStarts.Length);
        starts.ShouldAllBe(@event => @event.CausationId == @event.CorrelationId);
        CausesOf(events, handlings).ShouldBe(CausedByTheHandlingOf, ignoreOrder: true,
            "the message whose handling caused each event");
    }

    [Fact]
    public async Task TheOuterConfirmationSpan_CarriesAThirdId()
    {
        var purchase = AnotherCustomersPurchase();

        await Payments.Given([WorkshopRuns, .. WaitingForThePayment(purchase)])
            .When(PayOnTheCheckoutPage(purchase.PaymentId))
            .Then([], Ct);

        var events = await EventsOf(purchase);
        var payNow = CorrelationIdOf(events, "CheckoutSessionCreated");
        var confirmation = events.First(@event => @event.Type == "PaymentAuthorized").CausationId;
        var confirmations = Spans
            .Where(span => span.DisplayName == "handle ConfirmPaymentAuthorization")
            .Where(span => Attribute(span, "messaging.message.id") == confirmation)
            .ToDictionary(span => IsNested(span) ? "nested" : "outer",
                span => Attribute(span, "messaging.message.correlation_id"));

        confirmations.Keys.ShouldBe(["outer", "nested"], ignoreOrder: true);
        confirmations["nested"].ShouldBe(payNow);
        events.Select(@event => @event.CorrelationId).ShouldNotContain(confirmations["outer"]);
    }

    [Fact]
    public async Task BensPurchase_HasTwoMoreTraces()
    {
        var bensPurchase = await PurchaseOf(Ben);
        var anotherPurchase = AnotherCustomersPurchase();

        await Shipments.Given([WorkshopRuns, .. Completed(anotherPurchase), .. Paid(bensPurchase)])
            .When(SendPackage(bensPurchase))
            .Then([], Ct);

        var bensTraces = TracesOf(bensPurchase);
        var otherTraces = TracesOf(anotherPurchase);

        bensTraces.Count.ShouldBe(otherTraces.Count + 2,
            $"Ben's traces {string.Join(", ", bensTraces.Values)}, against another purchase's {string.Join(", ", otherTraces.Values)}");
        StartingAtTheOrdersPaymentsResponsesQueue(bensTraces)
            .ShouldBe(["handle PaymentAuthorized", "handle PaymentCaptured"], ignoreOrder: true);
        StartingAtTheOrdersPaymentsResponsesQueue(otherTraces).ShouldBeEmpty();
    }

    [Fact]
    public async Task AnotherCustomersPurchase_HasATraceForCheckOutAndOneForPayNow()
    {
        var purchase = AnotherCustomersPurchase();

        await Shipments.Given([WorkshopRuns, .. Paid(purchase)])
            .When(SendPackage(purchase))
            .Then([], Ct);

        TracesOf(purchase).Values
            .Where(root => root != "POST /customers/{customerId}/shopping-carts/current/product-items"
                           && !root.StartsWith("POST /sandbox/warehouse")
                           && !root.StartsWith("POST sandbox/warehouse"))
            .ShouldBe([
                "POST /customers/{customerId}/shopping-carts/current/checkout",
                "POST /customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session"
            ], ignoreOrder: true);
    }

    [Fact]
    public async Task BensPaymentsResponsesMessage_HasNoTraceparentButKeepsItsIds()
    {
        var bensPurchase = await PurchaseOf(Ben);
        var anotherPurchase = AnotherCustomersPurchase();

        await Payments.Given([WorkshopRuns, .. Paid(anotherPurchase), .. WaitingForThePayment(bensPurchase)])
            .When(PayOnTheCheckoutPage(bensPurchase.PaymentId))
            .Then([], Ct);

        var bensAnswers = RecordsAbout("payments-responses", bensPurchase.PaymentId.Tail);
        bensAnswers.ShouldNotBeEmpty();
        bensAnswers.ShouldAllBe(answer =>
            Header(answer, "traceparent") == null &&
            Header(answer, "correlationId") != null &&
            Header(answer, "causationId") != null &&
            Header(answer, "customerId") == Ben.Id.ToString() &&
            Header(answer, "messageId") != null);
        var otherAnswers = RecordsAbout("payments-responses", anotherPurchase.PaymentId.Tail);
        otherAnswers.ShouldNotBeEmpty();
        otherAnswers.ShouldAllBe(answer => Header(answer, "traceparent") != null);

        var events = await EventsOf(bensPurchase);
        CorrelationIdOf(events, "OrderPaymentAuthorized").ShouldBe(CorrelationIdOf(events, "PaymentAuthorized"),
            "the order's event keeps the correlation id of the payment's");
    }

    private Dictionary<ActivityTraceId, string> TracesOf(Purchase purchase)
    {
        var appSpans = Spans.Where(span => !span.Source.Name.StartsWith("Ogooreck")).ToList();
        var spanIds = appSpans.Select(span => span.SpanId).ToHashSet();
        var roots = appSpans
            .Where(span => !spanIds.Contains(span.ParentSpanId))
            .OrderBy(span => span.StartTimeUtc)
            .GroupBy(span => span.TraceId)
            .ToDictionary(trace => trace.Key, trace => trace.First().DisplayName);

        return SpansOf(purchase).Select(span => span.TraceId).Distinct()
            .ToDictionary(traceId => traceId, traceId => roots.GetValueOrDefault(traceId, ""));
    }

    private IReadOnlyList<string> StartingAtTheOrdersPaymentsResponsesQueue(
        Dictionary<ActivityTraceId, string> traces) =>
        Spans.Where(span => traces.ContainsKey(span.TraceId) && traces[span.TraceId] == span.DisplayName)
            .Where(span => span.DisplayName.StartsWith("handle "))
            .Where(span => Attribute(span, "messaging.destination.name") == OrdersPaymentsResponses)
            .Select(span => span.DisplayName)
            .ToList();

    private bool IsNested(Activity span) =>
        Spans.Any(parent => parent.SpanId == span.ParentSpanId && parent.DisplayName == "command.handle");

    private static Dictionary<string, string> CausesOf(IEnumerable<StoredEvent> events,
        IReadOnlyList<Activity> handlings)
    {
        var causes = new Dictionary<string, string>();
        foreach (var @event in events.Where(@event => !FlowStarts.Contains(@event.Type)))
            causes[@event.Type] = string.Join(", ", handlings
                .Where(handling => Attribute(handling, "messaging.message.id") == @event.CausationId &&
                                   Attribute(handling, "messaging.message.correlation_id") == @event.CorrelationId)
                .Select(handling => handling.DisplayName.Replace("handle ", ""))
                .Where(name => !name.Contains(' '))
                .Distinct());
        return causes;
    }

    private static string Describe(IEnumerable<StoredEvent> events) =>
        string.Join(", ", events.Select(@event => $"{@event.Type} ({@event.CorrelationId})"));
}
