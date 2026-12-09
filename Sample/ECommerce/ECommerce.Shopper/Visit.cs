using System.Text.Json;
using Microsoft.Extensions.Logging;
using static ECommerce.Shopper.ShopClient;

namespace ECommerce.Shopper;

public sealed class Visit(
    ShopClient shop,
    string name,
    bool named,
    Shopper.Goal goal,
    Guid productId,
    DateTimeOffset startAt,
    ILogger logger
)
{
    private enum Step
    {
        LogIn,
        AddProduct,
        CheckOut,
        WaitForOrder,
        OpenCheckout,
        CancelBeforePaying,
        Pay,
        DecidePackage,
        WaitForPaymentRetry,
        RetryPayment,
        WaitForRetriedPayment,
        Done
    }

    private const string CardThatPays = "4242 4242 4242 4242";
    private const string CardThatIsDeclined = "4000 0000 0000 0002";
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestRetry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(20);
    private static readonly IReadOnlyDictionary<string, string> NoHeaders = new Dictionary<string, string>();

    private readonly DateTimeOffset giveUpAt = startAt + Patience;
    private Step step = Step.LogIn;
    private DateTimeOffset nextAt = startAt;
    private int retries;
    private string? cartVersion;
    private string? paymentTail;
    private string? sessionId;
    private bool paidOnce;

    public string Name => name;

    public Shopper.Goal Goal => goal;

    public Guid? CustomerId { get; private set; }

    public string? OrderTail { get; private set; }

    public bool HasFailed { get; private set; }

    public bool IsOver => step == Step.Done;

    public bool HasCheckedOut => OrderTail != null;

    public bool IsDueAt(DateTimeOffset now) => step != Step.Done && now >= nextAt;

    public void Fail()
    {
        HasFailed = true;
        step = Step.Done;
    }

    public async Task Act(DateTimeOffset now, CancellationToken ct)
    {
        if (now > giveUpAt)
        {
            logger.LogInformation("{Customer} stopped waiting at step {Step}", name, step);
            step = Step.Done;
            return;
        }

        try
        {
            var done = step switch
            {
                Step.LogIn => await LogIn(ct),
                Step.AddProduct => await AddProduct(ct),
                Step.CheckOut => await CheckOut(ct),
                Step.WaitForOrder => await WaitForOrder(ct),
                Step.OpenCheckout => await OpenCheckout(ct),
                Step.CancelBeforePaying => await CancelBeforePaying(ct),
                Step.Pay => await Pay(ct),
                Step.DecidePackage => await DecidePackage(ct),
                Step.WaitForPaymentRetry => await WaitForPaymentRetry(ct),
                Step.RetryPayment => await RetryPayment(ct),
                Step.WaitForRetriedPayment => await WaitForRetriedPayment(ct),
                _ => true
            };

            if (done)
            {
                retries = 0;
                nextAt = now;
            }
            else
                RetryLater(now);
        }
        catch (Exception unreachable) when (unreachable is HttpRequestException or TaskCanceledException
                                           && !ct.IsCancellationRequested)
        {
            logger.LogInformation("{Customer} couldn't reach the shop: {Reason}", name, unreachable.Message);
            RetryLater(now);
        }
    }

    private void RetryLater(DateTimeOffset now)
    {
        var delay = FirstRetry * (1L << Math.Min(retries, 5));
        nextAt = now + (delay > LongestRetry ? LongestRetry : delay);
        retries++;
    }

    private async Task<bool> LogIn(CancellationToken ct)
    {
        var answer = named
            ? await shop.PostForm("/shop/named-customers/login", Form("name", name), ct)
            : await shop.PostForm("/shop/login", Form("name", name), ct);
        if (answer.Status == 503)
            return false;
        Expect(answer, 302, 303);

        var path = new Uri(new Uri("http://shop"), answer.Location!).AbsolutePath;
        CustomerId = Guid.Parse(path.Split('/')[3]);
        return MoveTo(Step.AddProduct);
    }

    private async Task<bool> AddProduct(CancellationToken ct)
    {
        var answer = await shop.PostJson($"/customers/{CustomerId}/shopping-carts/current/product-items",
            $$"""{"productId":"{{productId}}","quantity":1}""", ct);
        if (IsNotReadyYet(answer))
            return false;
        Expect(answer, 200);

        cartVersion = answer.ETag!;
        return MoveTo(Step.CheckOut);
    }

    private async Task<bool> CheckOut(CancellationToken ct)
    {
        var answer = await shop.Post($"/customers/{CustomerId}/shopping-carts/current/checkout",
            new Dictionary<string, string> { ["If-Match"] = cartVersion! }, ct);
        if (IsNotReadyYet(answer))
            return false;
        if (answer.Status is 409 or 412)
        {
            cartVersion = (await shop.Get($"/customers/{CustomerId}/shopping-carts/current", ct)).ETag
                          ?? cartVersion;
            return false;
        }

        Expect(answer, 202);

        OrderTail = answer.Location![(answer.Location!.LastIndexOf('/') + 1)..];
        logger.LogInformation("{Customer} checked out order {Order} to end with {Goal}", name, OrderTail, goal);
        return MoveTo(Step.WaitForOrder);
    }

    private async Task<bool> WaitForOrder(CancellationToken ct)
    {
        if (await Order(ct) is not { } order)
            return false;

        if (goal == Shopper.Goal.OutOfStockCanceled)
        {
            if (order.GetProperty("progress").GetString() != "OutOfStock")
                return false;

            Expect(await shop.Post($"{OrderPath()}/cancel", NoHeaders, ct), 202);
            return MoveTo(Step.Done);
        }

        if (goal == Shopper.Goal.CanceledRightAfterCheckout)
        {
            Expect(await shop.Post($"{OrderPath()}/cancel", NoHeaders, ct), 202);
            return MoveTo(Step.Done);
        }

        paymentTail = TailOf(order.GetProperty("paymentId").GetString()!);
        return MoveTo(Step.OpenCheckout);
    }

    private async Task<bool> OpenCheckout(CancellationToken ct)
    {
        var answer = await shop.Post($"{OrderPath()}/payments/{paymentTail}/checkout-session", NoHeaders, ct);
        if (IsNotReadyYet(answer))
            return false;
        Expect(answer, 303);

        sessionId = answer.Location![(answer.Location!.LastIndexOf('/') + 1)..];
        return MoveTo(goal == Shopper.Goal.CanceledThenPaid && !paidOnce ? Step.CancelBeforePaying : Step.Pay);
    }

    private async Task<bool> CancelBeforePaying(CancellationToken ct)
    {
        var answer = await shop.Post($"{OrderPath()}/cancel", NoHeaders, ct);
        if (IsNotReadyYet(answer))
            return false;
        Expect(answer, 202);

        return MoveTo(Step.Pay);
    }

    private async Task<bool> Pay(CancellationToken ct)
    {
        var card = goal == Shopper.Goal.CardDeclined ? CardThatIsDeclined : CardThatPays;
        var answer = await shop.PostForm($"/sandbox/checkout/{sessionId}", Form("cardNumber", card), ct);
        if (IsNotReadyYet(answer))
            return false;
        Expect(answer, goal == Shopper.Goal.CardDeclined ? 200 : 303);

        if (paidOnce)
            return MoveTo(Step.Done);
        paidOnce = true;

        return MoveTo(goal switch
        {
            Shopper.Goal.PackageSent or Shopper.Goal.PackageRejected or Shopper.Goal.PaidAgainAfterTheCaptureFailed
                or Shopper.Goal.PackageSentAndDeliveredAtOnce => Step.DecidePackage,
            _ => Step.Done
        });
    }

    private async Task<bool> DecidePackage(CancellationToken ct)
    {
        var decision = goal == Shopper.Goal.PackageRejected ? "reject" : "send";
        var answer = await shop.Post($"/sandbox/warehouse/shipments/{OrderTail}/{decision}", NoHeaders, ct);
        if (IsNotReadyYet(answer))
            return false;
        Expect(answer, 303);

        if (goal == Shopper.Goal.PackageSentAndDeliveredAtOnce)
            Expect(await shop.Post($"/sandbox/warehouse/shipments/{OrderTail}/deliver", NoHeaders, ct), 303);

        return MoveTo(goal == Shopper.Goal.PaidAgainAfterTheCaptureFailed ? Step.WaitForPaymentRetry : Step.Done);
    }

    private async Task<bool> WaitForPaymentRetry(CancellationToken ct)
    {
        if (await Order(ct) is not { } order)
            return false;

        return order.GetProperty("actions").EnumerateArray().Any(action => action.GetString() == "RetryPayment")
               && MoveTo(Step.RetryPayment);
    }

    private async Task<bool> RetryPayment(CancellationToken ct)
    {
        var answer = await shop.Post($"{OrderPath()}/retry-payment", NoHeaders, ct);
        if (IsNotReadyYet(answer))
            return false;
        Expect(answer, 202);

        return MoveTo(Step.WaitForRetriedPayment);
    }

    private async Task<bool> WaitForRetriedPayment(CancellationToken ct)
    {
        if (await Order(ct) is not { } order)
            return false;

        var retried = TailOf(order.GetProperty("paymentId").GetString()!);
        if (retried == paymentTail)
            return false;

        paymentTail = retried;
        return MoveTo(Step.OpenCheckout);
    }

    private async Task<JsonElement?> Order(CancellationToken ct)
    {
        var answer = await shop.Get(OrderPath(), ct);
        if (IsNotReadyYet(answer))
            return null;
        Expect(answer, 200);

        return JsonDocument.Parse(answer.Body).RootElement;
    }

    private string OrderPath() => $"/customers/{CustomerId}/orders/{OrderTail}";

    private bool MoveTo(Step next)
    {
        step = next;
        return true;
    }

    private static bool IsNotReadyYet(Answer answer) => answer.Status is 404 or 503;

    private static string TailOf(string urn) => urn.Split(':', 4)[3];

    private static Dictionary<string, string> Form(string field, string value) => new() { [field] = value };

    private void Expect(Answer answer, params int[] statuses)
    {
        if (statuses.Contains(answer.Status))
            return;

        throw new InvalidOperationException($"{name} got {answer.Status} at step {step}: {answer.Body}");
    }
}
