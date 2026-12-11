using Core.Events;
using Core.Messaging;
using Core.OpenTelemetry;
using JasperFx.Events;
using JasperFx.Events.Daemon;
using JasperFx.Events.Projections;
using Marten;
using Marten.Subscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Polly;
using Polly.Retry;
using MessageMetadata = Core.Events.MessageMetadata;

namespace Core.Marten.Subscriptions;

public class MartenEventPublisher(
    IServiceProvider serviceProvider,
    MartenConfig config,
    ILogger<MartenEventPublisher> logger
): SubscriptionBase
{
    private const int FailedAfterAttempts = 3;

    private ResiliencePipeline Retry => field ??= new ResiliencePipelineBuilder()
        .AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = args => ValueTask.FromResult(
                args.Outcome.Exception is { } failure
                && !args.Context.CancellationToken.IsCancellationRequested
                && !(args.AttemptNumber + 1 >= FailedAfterAttempts && FailsForGood(failure))
            ),
            MaxRetryAttempts = int.MaxValue,
            BackoffType = DelayBackoffType.Exponential,
            Delay = config.SubscriptionRetryInterval,
            MaxDelay = config.SubscriptionRetryInterval * 2,
            UseJitter = true,
            OnRetry = args =>
            {
                logger.LogError(
                    args.Outcome.Exception,
                    "Subscription '{Subscription}' failed; it continues from its checkpoint in {Delay} ms",
                    Name,
                    (long)args.RetryDelay.TotalMilliseconds
                );
                if (args.AttemptNumber + 1 == FailedAfterAttempts)
                    logger.LogError(
                        args.Outcome.Exception,
                        "Subscription '{Subscription}' is failed after {Attempts} attempts; it keeps retrying the event",
                        Name,
                        FailedAfterAttempts
                    );
                return default;
            }
        })
        .Build();

    public override async Task<IChangeListener> ProcessEventsAsync(
        EventRange eventRange,
        ISubscriptionController subscriptionController,
        IDocumentOperations operations,
        CancellationToken token
    )
    {
        foreach (var @event in eventRange.Events)
        {
            var attempts = 0;
            var failed = false;
            try
            {
                await Retry.ExecuteAsync(ct =>
                {
                    if (++attempts > FailedAfterAttempts && !failed)
                    {
                        failed = true;
                        EventStoreObservations.SubscriptionFailed(Name);
                    }

                    return new ValueTask(Handle(@event, ct));
                }, token).ConfigureAwait(false);
            }
            catch (Exception failure) when (FailsForGood(failure))
            {
                DeadLetterCount.Add(@event.EventTypeName, Name);
                logger.LogError(
                    failure,
                    "Subscription '{Subscription}' dead-lettered the event at {Sequence} after {Attempts} attempts; it goes on with the next one",
                    Name,
                    @event.Sequence,
                    FailedAfterAttempts
                );
                await subscriptionController.RecordDeadLetterEventAsync(@event, failure).ConfigureAwait(false);
            }
            finally
            {
                if (failed)
                    EventStoreObservations.SubscriptionRecovered(Name);
            }
        }

        return NullChangeListener.Instance;
    }

    private async Task Handle(IEvent @event, CancellationToken ct)
    {
        var eventType = @event.Data.GetType();
        var metadata = new MessageMetadata(
            @event.Id.ToString(),
            @event.CorrelationId ?? @event.Id.ToString(),
            @event.CausationId ?? @event.CorrelationId ?? @event.Id.ToString(),
            @event.Headers?.GetValueOrDefault(MessageContext.CustomerId)?.ToString(),
            TelemetryPropagator.Extract(@event.Headers, ExtractTraceContextFromMessageMetadata),
            @event.StreamKey!,
            (ulong)@event.Version,
            (ulong)@event.Sequence
        );

        await MessageContext.Handle($"handle {eventType.Name}", metadata, async () =>
        {
            try
            {
                await using var scope = serviceProvider.CreateAsyncScope();

                await Process(scope.ServiceProvider, @event, metadata, ct).ConfigureAwait(false);
            }
            finally
            {
                EventStoreObservations.Delivered(Name, @event.Timestamp);
            }
        }).ConfigureAwait(false);
    }

    protected virtual Task Process(
        IServiceProvider services,
        IEvent @event,
        MessageMetadata metadata,
        CancellationToken ct
    ) =>
        MessageProcessor.Handle(services, MessageEnvelope.From(@event.Data, metadata), ct);

    private static bool FailsForGood(Exception failure)
    {
        for (var current = failure; current != null; current = current.InnerException)
            if (current is UnreadableMessageException or PostgresException { IsTransient: false })
                return true;

        return false;
    }

    private IEnumerable<string> ExtractTraceContextFromMessageMetadata(Dictionary<string, object>? headers, string key)
    {
        try
        {
            if (headers!.TryGetValue(key, out var value) != true)
                return [];

            var stringValue = value.ToString();

            return stringValue != null
                ? [stringValue]
                : [];
        }
        catch (Exception ex)
        {
            logger.LogError("Failed to extract trace context: {ex}", ex);
            return [];
        }
    }
}
