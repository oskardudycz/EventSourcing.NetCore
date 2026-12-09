using Core.Extensions;
using Core.KurrentDB.Subscriptions.Batch;
using Core.KurrentDB.Subscriptions.Checkpoints;
using Core.KurrentDB.Subscriptions.Filtering;
using Core.Messaging;
using Grpc.Core;
using KurrentDB.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Wrap;
using static Core.KurrentDB.Subscriptions.Checkpoints.ISubscriptionCheckpointRepository;

namespace Core.KurrentDB.Subscriptions;

public class KurrentDBSubscriptionToAllOptions
{
    public required string SubscriptionId { get; init; }

    public SubscriptionFilterOptions FilterOptions { get; set; } =
        new(EventFilters.ExcludeSystemAndCheckpointEvents);

    public Action<KurrentDBClientOperationOptions>? ConfigureOperation { get; set; }
    public UserCredentials? Credentials { get; set; }
    public bool ResolveLinkTos { get; set; }
    public bool IgnoreDeserializationErrors { get; set; } = true;

    public int BatchSize { get; set; } = 1;
    public TimeSpan BatchDeadline { get; set; } = TimeSpan.FromMilliseconds(50);
}

public class KurrentDBSubscriptionToAll(
    KurrentDBClient kurrentDBClient,
    IServiceScopeFactory serviceScopeFactory,
    KurrentDBStreams streams,
    ILogger<KurrentDBSubscriptionToAll> logger
)
{
    public enum ProcessingStatus
    {
        NotStarted,
        Starting,
        Started,
        Paused,
        Errored,
        Stopped
    }

    public record EventBatch(string SubscriptionId, ResolvedEvent[] Events);

    public KurrentDBSubscriptionToAllOptions Options { get; set; } = null!;

    public Func<IServiceProvider, IMessageProcessor[]> GetProcessors { get; set; } = null!;

    public ProcessingStatus Status = ProcessingStatus.NotStarted;

    public string SubscriptionId => streams.Prefix + Options.SubscriptionId;

    private SubscriptionFilterOptions FilterOptions =>
        streams.Prefix == "" ? Options.FilterOptions : new SubscriptionFilterOptions(StreamFilter.Prefix(streams.Prefix));

    public async Task SubscribeToAll(Checkpoint checkpoint, CancellationToken ct)
    {
        Status = ProcessingStatus.Starting;

        logger.LogInformation("Subscription to all '{SubscriptionId}'", SubscriptionId);

        await RetryPolicy.ExecuteAsync(token =>
                OnSubscribe(checkpoint, token), ct
        ).ConfigureAwait(false);
    }

    private async Task OnSubscribe(Checkpoint checkpoint, CancellationToken ct)
    {
        var subscription = kurrentDBClient
            .SubscribeToAll(
                checkpoint != Checkpoint.None ? FromAll.After(checkpoint) : FromAll.Start,
                Options.ResolveLinkTos,
                FilterOptions,
                Options.Credentials,
                ct
            )
            .Batch(Options.BatchSize, Options.BatchDeadline, ct);

        Status = ProcessingStatus.Started;

        logger.LogInformation("Subscription to all '{SubscriptionId}' started", SubscriptionId);

        await foreach (var events in subscription)
        {
            var batch = new EventBatch(SubscriptionId, events.ToArray());
            var result = await ProcessBatch(batch, checkpoint, ct).ConfigureAwait(false);

            if (result is StoreResult.Success success)
                checkpoint = success.Checkpoint;
        }
    }

    private async Task<StoreResult> ProcessBatch(EventBatch batch, Checkpoint lastCheckpoint, CancellationToken ct)
    {
        try
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var checkpointer = scope.ServiceProvider.GetRequiredService<IEventsBatchCheckpointer>();

            return await checkpointer.Process(
                batch.Events,
                lastCheckpoint,
                new BatchProcessingOptions(
                    batch.SubscriptionId,
                    Options.IgnoreDeserializationErrors,
                    GetProcessors(scope.ServiceProvider)
                ),
                ct
            ).ConfigureAwait(false);
        }
        catch (Exception exc)
        {
            // TODO: How would you implement Dead-Letter Queue here?
            logger.LogError(exc, "Error while handling batch");
            throw;
        }
    }

    private AsyncPolicyWrap RetryPolicy
    {
        get
        {
            var generalPolicy = Policy.Handle<Exception>(ex => !IsCancelledByUser(ex))
                .WaitAndRetryForeverAsync(
                    sleepDurationProvider: _ =>
                        TimeSpan.FromMilliseconds(1000 + new Random((int)DateTime.UtcNow.Ticks).Next(1000)),
                    onRetry: (exception, _, _) =>
                        logger.LogWarning("Subscription was dropped: {Exception}", exception)
                );

            var fallbackPolicy = Policy.Handle<OperationCanceledException>()
                .Or<RpcException>(IsCancelledByUser)
                .FallbackAsync(_ =>
                    {
                        logger.LogWarning("Subscription to all '{SubscriptionId}' dropped by client", SubscriptionId);
                        return Task.CompletedTask;
                    }
                );

            return Policy.WrapAsync(generalPolicy, fallbackPolicy);
        }
    }

    private static bool IsCancelledByUser(RpcException rpcException) =>
        rpcException.StatusCode == StatusCode.Cancelled
        || rpcException.InnerException is ObjectDisposedException;

    private static bool IsCancelledByUser(Exception exception) =>
        exception is OperationCanceledException
        || exception is RpcException rpcException && IsCancelledByUser(rpcException);
}
