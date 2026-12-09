using System.Collections.Concurrent;
using Core.Messaging;
using JasperFx.Events;
using Npgsql;

namespace Core.Marten.Subscriptions.Faults;

public class SubscriptionFaults(TimeProvider clock)
{
    public record EventMatch(string? Subscription, Type Type, string? CustomerId)
    {
        public static EventMatch Of(string subscription, Type type, string customerId) =>
            new(subscription, type, customerId);

        public static EventMatch InEverySubscription(Type type, string customerId) => new(null, type, customerId);

        public bool Matches(string subscription, IEvent @event) =>
            (Subscription == null || Subscription == subscription)
            && Type.IsInstanceOfType(@event.Data)
            && (CustomerId == null || CustomerId == CustomerOf(@event));
    }

    public abstract record Fault(EventMatch Match);

    public record FailOnceAfterHandling(EventMatch Match): Fault(Match);

    public record FailEveryWrite(EventMatch Match): Fault(Match);

    public record SlowWrite(EventMatch Match, TimeSpan By): Fault(Match);

    private record Delivery(string Subscription, string StreamId, Type Type);

    private record Failure(string Subscription, Guid EventId);

    private readonly ConcurrentDictionary<Fault, bool> switchedOn = new();
    private readonly ConcurrentDictionary<(string Subscription, Type Type), bool> handled = new();
    private readonly ConcurrentDictionary<Delivery, int> deliveries = new();
    private readonly ConcurrentDictionary<Failure, bool> failedOnce = new();

    public void SwitchOn(Fault fault) => switchedOn[fault] = true;

    public void SwitchOffEverything() => switchedOn.Clear();

    public void SwitchOff(Fault fault) => switchedOn.TryRemove(fault, out _);

    public bool IsOn(Fault fault) => switchedOn.ContainsKey(fault);

    public IReadOnlyList<string> SubscriptionsHandling(Type type) =>
        handled.Keys
            .Where(subscription => type.IsAssignableTo(subscription.Type) || subscription.Type.IsAssignableTo(type))
            .Select(subscription => subscription.Subscription)
            .Distinct()
            .Order()
            .ToList();

    public int DeliveriesOf(string subscription, string streamId, Type type) =>
        deliveries.GetValueOrDefault(new Delivery(subscription, streamId, type));

    public async Task Around(string subscription, IEvent @event, Func<Task> handle)
    {
        handled[(subscription, @event.Data.GetType())] = true;

        var hitting = switchedOn.Keys.Where(fault => fault.Match.Matches(subscription, @event)).ToList();
        if (hitting.Count == 0)
        {
            await handle().ConfigureAwait(false);
            return;
        }

        deliveries.AddOrUpdate(new Delivery(subscription, @event.StreamKey!, @event.Data.GetType()), 1,
            (_, delivered) => delivered + 1);

        await handle().ConfigureAwait(false);

        foreach (var fault in hitting)
        {
            switch (fault)
            {
                case SlowWrite slow:
                    await HoldWhileOn(slow).ConfigureAwait(false);
                    break;
                case FailEveryWrite:
                    throw WriteFailed();
                case FailOnceAfterHandling when failedOnce.TryAdd(new Failure(subscription, @event.Id), true):
                    throw WriteFailed();
            }
        }
    }

    private async Task HoldWhileOn(SlowWrite slow)
    {
        var until = clock.GetUtcNow() + slow.By;
        while (IsOn(slow) && clock.GetUtcNow() < until)
            await Task.Delay(TimeSpan.FromMilliseconds(10)).ConfigureAwait(false);
    }

    private static string? CustomerOf(IEvent @event) =>
        @event.Headers?.GetValueOrDefault(MessageContext.CustomerId)?.ToString();

    private static NpgsqlException WriteFailed() =>
        new("The database connection was lost before the commit");
}
