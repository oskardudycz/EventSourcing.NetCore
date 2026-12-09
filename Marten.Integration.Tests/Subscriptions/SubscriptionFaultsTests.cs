using System.Collections.Concurrent;
using System.Diagnostics;
using Core.Events;
using Core.Marten;
using Core.Marten.Subscriptions;
using Core.Marten.Subscriptions.Faults;
using Core.Messaging;
using Core.Testing.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;
using static Core.Marten.Subscriptions.Faults.SubscriptionFaults;

namespace Marten.Integration.Tests.Subscriptions;

public class SubscriptionFaultsTests(PostgresContainerFixture postgres): StoreSubscriptionTest(postgres)
{
    public record CounterStarted(string CounterId);

    private record StartedCounter(string StreamId, long Sequence, Guid EventId);

    private const string Subscription = nameof(MartenEventPublisher);
    private const string OtherSubscription = "OtherEventPublisher";

    private readonly SubscriptionFaults faults = new(TimeProvider.System);
    private readonly string customer = Guid.CreateVersion7().ToString();
    private readonly string otherCustomer = Guid.CreateVersion7().ToString();
    private readonly string customersCounter = Guid.CreateVersion7().ToString();
    private readonly string otherCustomersCounter = Guid.CreateVersion7().ToString();
    private readonly ConcurrentDictionary<string, int> deliveries = new();
    private readonly ConcurrentDictionary<string, bool> counters = new();
    private readonly ErrorLogs errors = new();

    [Fact]
    public async Task FailingOnceAfterTheHandlerDeliversTheEventAgainForTheMatchedCustomerOnly()
    {
        faults.SwitchOn(new FailOnceAfterHandling(EventMatch.Of(Subscription, typeof(CounterStarted), customer)));
        await SubscribeTheCounters();

        await StartCounterAs(customer, customersCounter);
        await StartCounterAs(otherCustomer, otherCustomersCounter);
        await CaughtUp();

        counters.ShouldContainKey(customersCounter);
        DeliveriesOf(customersCounter).ShouldBe(2);
        DeliveriesOf(otherCustomersCounter).ShouldBe(1);
        counters.ShouldContainKey(otherCustomersCounter);
    }

    [Fact]
    public async Task FailingOnceAfterTheHandlerLogsTheFailureAndMarksTheHandleSpanOfThatAttemptAsAnError()
    {
        faults.SwitchOn(new FailOnceAfterHandling(EventMatch.Of(Subscription, typeof(CounterStarted), customer)));
        await SubscribeTheCounters(services => services.AddSingleton<ILoggerProvider>(errors));

        var started = await StartCounterAs(customer, customersCounter);
        await Eventually(() => HandleSpansOf(started).Count == 2);

        HandleSpansOf(started).Select(span => span.Status).ShouldBe([ActivityStatusCode.Error, ActivityStatusCode.Unset]);
        errors.Messages.ShouldContain(message =>
            message.StartsWith($"Subscription '{Subscription}' failed; it continues from its checkpoint in "));
    }

    private List<Activity> HandleSpansOf(StartedCounter started) =>
        FinishedSpans.All
            .Where(span => span.DisplayName == $"handle {nameof(CounterStarted)}"
                           && Equals(span.GetTagItem("messaging.message.id"), started.EventId.ToString()))
            .OrderBy(span => span.StartTimeUtc)
            .ToList();

    [Fact]
    public async Task FailingEveryWriteKeepsTheCheckpointBeforeTheEventAndSwitchingItOffLetsTheSubscriptionCatchUp()
    {
        var failing = new FailEveryWrite(EventMatch.Of(Subscription, typeof(CounterStarted), customer));
        faults.SwitchOn(failing);
        await SubscribeTheCounters();

        var stuckOn = await StartCounterAs(customer, customersCounter);
        await StartCounterAs(otherCustomer, otherCustomersCounter);

        await Eventually(() => DeliveriesOf(customersCounter) >= 3);
        DeliveriesOf(otherCustomersCounter).ShouldBe(0);
        (await CheckpointOf(Subscription)).ShouldBeLessThan(stuckOn.Sequence);

        faults.SwitchOff(failing);

        await Eventually(() => counters.ContainsKey(otherCustomersCounter));
        counters.ShouldContainKey(customersCounter);
    }

    [Fact]
    public async Task SlowingTheWriteDelaysOnlyTheMatchedEventsByTheSetTime()
    {
        var slowdown = TimeSpan.FromMilliseconds(100);
        faults.SwitchOn(new SlowWrite(EventMatch.Of(Subscription, typeof(CounterStarted), customer), slowdown));
        await SubscribeTheCounters();

        var otherCustomersWrite = await TimeToProcess(() => StartCounterAs(otherCustomer, otherCustomersCounter));
        var customersWrite = await TimeToProcess(() => StartCounterAs(customer, customersCounter));

        otherCustomersWrite.ShouldBeLessThan(customersWrite);
        customersWrite.ShouldBeGreaterThanOrEqualTo(slowdown);
    }

    [Fact]
    public async Task AFaultInEverySubscriptionHitsEachSubscriptionThatHandlesTheEvent()
    {
        faults.SwitchOn(new FailOnceAfterHandling(EventMatch.InEverySubscription(typeof(CounterStarted), customer)));
        await SubscribeTheCounters(services => services.ConfigureMarten((sp, options) =>
            options.Events.Subscribe(new FaultyMartenEventPublisher(
                sp,
                sp.GetRequiredService<MartenConfig>(),
                sp.GetRequiredService<ILogger<MartenEventPublisher>>(),
                faults
            )
            { Name = OtherSubscription })));

        var started = await StartCounterAs(customer, customersCounter);

        await Eventually(() =>
        {
            var handling = faults.SubscriptionsHandling(typeof(CounterStarted));
            return handling.Contains(Subscription) && handling.Contains(OtherSubscription) && handling.All(name =>
                faults.DeliveriesOf(name, started.StreamId, typeof(CounterStarted)) == 2);
        });
    }

    private Task SubscribeTheCounters(Action<IServiceCollection>? configure = null) =>
        StartApp(services =>
        {
            services
                .AddSubscriptionFaults(faults)
                .AddEventHandler<CounterStarted>((started, _) =>
                {
                    if (started.CounterId != customersCounter && started.CounterId != otherCustomersCounter)
                        return Task.CompletedTask;

                    deliveries.AddOrUpdate(started.CounterId, 1, (_, delivered) => delivered + 1);
                    counters[started.CounterId] = true;
                    return Task.CompletedTask;
                });
            configure?.Invoke(services);
        });

    private async Task<StartedCounter> StartCounterAs(string customerId, string counterId)
    {
        using var forCustomer = MessageContext.ForCustomer(customerId);
        var streamId = await Append(new CounterStarted(counterId));

        await using var session = Store.QuerySession();
        var started = (await session.Events.FetchStreamAsync(streamId, token: Ct)).Single();
        return new StartedCounter(streamId, started.Sequence, started.Id);
    }

    private async Task<long> CheckpointOf(string subscription)
    {
        var progress = await Store.Advanced.AllProjectionProgress(token: Ct);
        return progress.Where(shard => shard.ShardName.StartsWith(subscription)).Select(shard => shard.Sequence)
            .DefaultIfEmpty(0).Single();
    }

    private async Task<TimeSpan> TimeToProcess(Func<Task<StartedCounter>> append)
    {
        var counter = await append();
        var started = Stopwatch.GetTimestamp();
        await Eventually(async () => await CheckpointOf(Subscription) >= counter.Sequence);
        return Stopwatch.GetElapsedTime(started);
    }

    private int DeliveriesOf(string counterId) => deliveries.GetValueOrDefault(counterId);

    private static Task Eventually(Func<bool> condition) => Eventually(() => Task.FromResult(condition()));

    private static async Task Eventually(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("The condition was not met in 10 seconds");

            await Task.Delay(10, Ct);
        }
    }

    private sealed class ErrorLogs: ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
                Messages.Enqueue(formatter(state, exception));
        }

        public void Dispose() { }
    }
}
