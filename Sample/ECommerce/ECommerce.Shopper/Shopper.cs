using ECommerce.Workshop;
using Microsoft.Extensions.Logging;
using Shipments.Sandbox;

namespace ECommerce.Shopper;

public class Shopper(ShopClient shop, Scenario? scenario, Func<DateTimeOffset> now, ILogger logger)
{
    public enum Goal
    {
        PackageSent,
        PackageRejected,
        CardDeclined,
        OutOfStockCanceled,
        PaidOnly,
        CanceledThenPaid,
        CanceledRightAfterCheckout,
        PackageSentAndDeliveredAtOnce,
        PaidAgainAfterTheCaptureFailed
    }

    public record Purchase(string Customer, Guid? CustomerId, string? OrderTail, Goal Goal, bool Failed);

    private const int Seed = 2026;
    private const int PurchasesInACycle = 20;
    private static readonly TimeSpan ShortestPause = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(20);

    private readonly Random random = new(Seed);
    private readonly List<Visit> visits = [];
    private readonly List<Visit> checkedOut = [];
    private readonly Dictionary<Scenario.NamedCustomer, int> namedVisits = [];
    private DateTimeOffset? startedAt;
    private DateTimeOffset nextBackgroundAt;
    private int backgroundCustomers;

    public async Task<bool> ShopAnswers(CancellationToken ct)
    {
        try
        {
            return (await shop.Get("/shop/login", ct)).Status == 200;
        }
        catch (Exception unreachable) when (unreachable is HttpRequestException or TaskCanceledException
                                            && !ct.IsCancellationRequested)
        {
            return false;
        }
    }

    public async Task RunDue(CancellationToken ct)
    {
        var at = now();
        if (startedAt == null)
        {
            startedAt = at;
            nextBackgroundAt = at;
        }

        while (at >= nextBackgroundAt)
        {
            visits.Add(BackgroundCustomer(nextBackgroundAt));
            nextBackgroundAt += Pause();
        }

        foreach (var customer in scenario?.Customers ?? [])
            StartIfDue(customer, at);

        foreach (var visit in visits.ToList())
        {
            if (!visit.IsDueAt(at))
                continue;

            try
            {
                await visit.Act(at, ct);
            }
            catch (InvalidOperationException failed)
            {
                logger.LogWarning("{Customer} stopped shopping: {Reason}", visit.Name, failed.Message);
                visit.Fail();
            }

            lock (checkedOut)
                if (visit.HasCheckedOut && !checkedOut.Contains(visit))
                    checkedOut.Add(visit);
        }

        visits.RemoveAll(visit => visit.IsOver);
    }

    public IReadOnlyList<Purchase> Purchases()
    {
        lock (checkedOut)
            return checkedOut
                .Select(visit => new Purchase(visit.Name, visit.CustomerId, visit.OrderTail, visit.Goal, visit.HasFailed))
                .ToList();
    }

    private Visit BackgroundCustomer(DateTimeOffset at)
    {
        var number = backgroundCustomers++;
        var goal = (number % PurchasesInACycle) switch
        {
            4 => Goal.CardDeclined,
            9 => Goal.OutOfStockCanceled,
            14 => Goal.PackageRejected,
            _ => Goal.PackageSent
        };
        var product = goal == Goal.OutOfStockCanceled ? DemoProducts.SoldOut() : InStock();

        return new Visit(shop, $"Shopper {number + 1}", false, goal, product.Id, at, logger);
    }

    private void StartIfDue(Scenario.NamedCustomer customer, DateTimeOffset at)
    {
        var started = namedVisits.GetValueOrDefault(customer);
        if (started > 0 && customer.BuysAgainEvery == null)
            return;

        var dueAt = startedAt!.Value + customer.Moment + (customer.BuysAgainEvery ?? TimeSpan.Zero) * started;
        if (at < dueAt)
            return;

        namedVisits[customer] = started + 1;
        visits.Add(new Visit(shop, customer.Name, true, GoalOf(customer.Plays), DemoProducts.All()[0].Id, at,
            logger));
    }

    private static Goal GoalOf(Scenario.Plays plays) =>
        plays switch
        {
            Scenario.Plays.BuysPaysAndGetsThePackageSent => Goal.PackageSent,
            Scenario.Plays.BuysAndPays => Goal.PaidOnly,
            Scenario.Plays.CancelsAndThenPays => Goal.CanceledThenPaid,
            Scenario.Plays.CancelsRightAfterCheckout => Goal.CanceledRightAfterCheckout,
            Scenario.Plays.BuysPaysAndGetsThePackageSentAndDeliveredAtOnce => Goal.PackageSentAndDeliveredAtOnce,
            Scenario.Plays.PaysAgainAfterTheCaptureFailed => Goal.PaidAgainAfterTheCaptureFailed,
            _ => throw new ArgumentOutOfRangeException(nameof(plays), plays, null)
        };

    private DemoProducts.Product InStock()
    {
        var products = DemoProducts.All().Where(product => product != DemoProducts.SoldOut()).ToList();

        return products[random.Next(products.Count)];
    }

    private TimeSpan Pause() =>
        ShortestPause + TimeSpan.FromMilliseconds(random.NextDouble() * (LongestPause - ShortestPause).TotalMilliseconds);
}
