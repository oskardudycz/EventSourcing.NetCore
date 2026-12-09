using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;
using Core.Commands;
using Core.Events;
using Core.Messaging;
using OpenTelemetry;
using static Core.Testing.Messaging.MessageFaults;

namespace Core.Testing.Messaging;

public sealed class FaultyMessageBus(IMessageBus bus, MessageFaults faults)
    : IMessageBus, IEventBus, ICommandBus, IDisposable
{
    private readonly ConcurrentDictionary<Guid, ITimer?> pending = new();
    private readonly ConcurrentDictionary<Task, bool> sending = new();
    private TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int held;

    public MessageFaults Faults => faults;

    public int DelayedMessages => pending.Count;

    public int HeldHandlers => Volatile.Read(ref held);

    public Task Publish(IReadOnlyList<object> messages, CancellationToken ct) =>
        Publish(messages, Baggage.Current.GetBaggage(MessageContext.CustomerId), ct);

    private async Task Publish(IReadOnlyList<object> messages, string? customerId, CancellationToken ct)
    {
        var hitting = messages.Select(message => faults.Hitting(message, customerId)).ToList();

        if (hitting.All(faultsOfMessage => faultsOfMessage.Count == 0))
        {
            await bus.Publish(messages, ct).ConfigureAwait(false);
            return;
        }

        if (hitting.SelectMany(faultsOfMessage => faultsOfMessage).Any(fault => fault is FailEveryPublish))
            throw new IOException("The message broker is unreachable",
                new SocketException((int)SocketError.ConnectionRefused));

        for (var position = 0; position < messages.Count; position++)
        {
            if (hitting[position].OfType<Delay>().FirstOrDefault() is { } delay)
                Later(messages[position], position, hitting[position], delay.By);
            else
                await Send(messages[position], position, hitting[position], ct).ConfigureAwait(false);
        }
    }

    Task IEventBus.Publish(IMessageEnvelope @event, CancellationToken ct) =>
        Publish([@event.Message], @event.Metadata.CustomerId ?? Baggage.Current.GetBaggage(MessageContext.CustomerId),
            ct);

    Task ICommandBus.Send<TCommand>(TCommand command, CancellationToken ct) =>
        Publish([command], ct);

    public Task WhenHeldHandlers(int count, CancellationToken ct) =>
        When(() => HeldHandlers == count, ct);

    public Task WhenDelayedMessages(int count, CancellationToken ct) =>
        When(() => DelayedMessages == count, ct);

    public void Dispose()
    {
        foreach (var timer in pending.Values)
            timer?.Dispose();
        pending.Clear();
    }

    internal async Task HoldWhenSlow(IMessageEnvelope envelope, CancellationToken ct)
    {
        foreach (var slow in faults.Hitting(envelope.Message, envelope.Metadata.CustomerId).OfType<SlowHandling>())
        {
            var release = Task.Delay(slow.By, faults.Clock, ct);
            Interlocked.Increment(ref held);
            Changed();
            try
            {
                await release.ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Decrement(ref held);
                Changed();
            }
        }
    }

    internal Task WhenDelayedMessagesSent(CancellationToken ct) =>
        Task.WhenAll(sending.Keys).WaitAsync(ct);

    private async Task Send(object message, int position, IReadOnlyList<Fault> hitting, CancellationToken ct)
    {
        using var batch = MessageContext.PublishingAtBatchPosition(position);
        var removesTraceContext = hitting.OfType<RemoveTraceContext>().Any();
        var trace = Activity.Current;
        using var withoutTraceContext = removesTraceContext ? MessageContext.WithoutTraceContext() : null;
        if (removesTraceContext)
            Activity.Current = null;

        try
        {
            await bus.Publish([message], ct).ConfigureAwait(false);
            if (hitting.OfType<DeliverTwice>().Any())
                await bus.Publish([message], ct).ConfigureAwait(false);
        }
        finally
        {
            if (removesTraceContext)
                Activity.Current = trace;
        }
    }

    private void Later(object message, int position, IReadOnlyList<Fault> hitting, TimeSpan by)
    {
        var baggage = Baggage.Current;
        var parent = Activity.Current?.Context ?? default;
        var id = Guid.NewGuid();
        pending[id] = null;
        var timer = faults.Clock.CreateTimer(state =>
        {
            if (!pending.TryRemove(id, out var due))
                return;

            due?.Dispose();
            Task sent;
            using (ExecutionContext.SuppressFlow())
                sent = Task.Run(() => SendLater(message, position, hitting, baggage, parent));
            if (!sent.IsCompletedSuccessfully)
                sending[sent] = true;
            sent.GetAwaiter().OnCompleted(() =>
            {
                if (sent.IsCompletedSuccessfully)
                    sending.TryRemove(sent, out _);
            });
            Changed();
        }, null, by, Timeout.InfiniteTimeSpan);

        if (!pending.TryUpdate(id, timer, null))
            timer.Dispose();
        Changed();
    }

    private async Task SendLater(
        object message,
        int position,
        IReadOnlyList<Fault> hitting,
        Baggage baggage,
        ActivityContext parent
    )
    {
        Baggage.Current = baggage;
        using var publishing = new Activity("publish delayed");
        if (parent != default)
            publishing.SetParentId(parent.TraceId, parent.SpanId, parent.TraceFlags);
        publishing.Start();

        await Send(message, position, hitting, CancellationToken.None).ConfigureAwait(false);
    }

    private void Changed() =>
        Interlocked.Exchange(ref changed, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously))
            .TrySetResult();

    private async Task When(Func<bool> reached, CancellationToken ct)
    {
        while (true)
        {
            var next = Volatile.Read(ref changed).Task;
            if (reached())
                return;

            await next.WaitAsync(ct).ConfigureAwait(false);
        }
    }
}
