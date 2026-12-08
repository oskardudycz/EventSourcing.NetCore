using System.Collections.Concurrent;

namespace Core.Testing.Messaging;

public class MessageFaults(TimeProvider clock)
{
    public record MessageMatch(Type Type, string? CustomerId)
    {
        public static MessageMatch Of(Type type, string customerId) => new(type, customerId);

        public static MessageMatch EveryMessage() => new(typeof(object), null);

        public bool Matches(object message, string? customerId) =>
            Type.IsInstanceOfType(message) && (CustomerId == null || CustomerId == customerId);
    }

    public abstract record Fault(MessageMatch Match);

    public record RemoveTraceContext(MessageMatch Match): Fault(Match);

    public record DeliverTwice(MessageMatch Match): Fault(Match);

    public record Delay(MessageMatch Match, TimeSpan By): Fault(Match);

    public record SlowHandling(MessageMatch Match, TimeSpan By): Fault(Match);

    public record FailEveryPublish(MessageMatch Match, TimeSpan Lasting): Fault(Match);

    private readonly ConcurrentDictionary<Fault, DateTimeOffset> switchedOnUntil = new();

    public TimeProvider Clock => clock;

    public void SwitchOn(Fault fault) =>
        switchedOnUntil[fault] = fault is FailEveryPublish failing
            ? clock.GetUtcNow() + failing.Lasting
            : DateTimeOffset.MaxValue;

    public void SwitchOffEverything() => switchedOnUntil.Clear();

    public void SwitchOff(Fault fault) => switchedOnUntil.TryRemove(fault, out _);

    public bool IsOn(Fault fault) =>
        switchedOnUntil.TryGetValue(fault, out var until) && clock.GetUtcNow() < until;

    internal IReadOnlyList<Fault> Hitting(object message, string? customerId) =>
        switchedOnUntil.Keys.Where(IsOn).Where(fault => fault.Match.Matches(message, customerId)).ToList();
}
