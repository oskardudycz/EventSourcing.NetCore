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

    private readonly ResiliencePipeline retry = new ResiliencePipelineBuilder()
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
                if (args.AttemptNumber + 1 == FailedAfterAttempts)
                    logger.LogError(
                        args.Outcome.Exception,
                        "Subscription '{Subscription}' is failed after {Attempts} attempts; it keeps retrying the event",
                        nameof(MartenEventPublisher),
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
            try
            {
                await retry.ExecuteAsync(ct => new ValueTask(Handle(@event, ct)), token).ConfigureAwait(false);
            }
            catch (Exception failure) when (FailsForGood(failure))
            {
                logger.LogError(
                    failure,
                    "Subscription '{Subscription}' dead-lettered the event at {Sequence} after {Attempts} attempts; it goes on with the next one",
                    nameof(MartenEventPublisher),
                    @event.Sequence,
                    FailedAfterAttempts
                );
                await subscriptionController.RecordDeadLetterEventAsync(@event, failure).ConfigureAwait(false);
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
            new MessageSource.InStream(@event.StreamKey!, (ulong)@event.Version, (ulong)@event.Sequence, @event.Timestamp)
        );

        await MessageContext.Handle($"handle {eventType.Name}", metadata, async () =>
        {
            await using var scope = serviceProvider.CreateAsyncScope();

            await MessageProcessor.Handle(scope.ServiceProvider, MessageEnvelope.From(@event.Data, metadata), ct)
                .ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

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
