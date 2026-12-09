using Core.Events;
using Core.Messaging;
using Core.OpenTelemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Polly;
using Polly.Retry;

namespace Core.PostgreSQL.OffsetBased;

public class OffsetBasedConsumer(
    IServiceProvider services,
    NpgsqlDataSource dataSource,
    MessageSerializer serializer,
    ProcessorsTable processors,
    OffsetBasedOutboxOptions options,
    IEnumerable<OutboxProcessor> registered,
    TimeProvider clock,
    ILogger<OffsetBasedConsumer> logger
): BackgroundService
{
    private const int FailedAfterAttempts = 3;

    private readonly IReadOnlyList<ProcessorLoop> processorLoops =
        registered.Select(processor => new ProcessorLoop(processor, new CatchUpSignal(clock))).ToList();

    public async Task CaughtUp(CancellationToken ct)
    {
        var lastCommitted = await processors.LastCommitted(dataSource, ct).ConfigureAwait(false);
        var stuckBehindAWriter = await processors.HasWritersInProgress(dataSource, ct).ConfigureAwait(false);

        await Task.WhenAll(processorLoops.Select(loop => loop.Signal.CaughtUp(
            () => stuckBehindAWriter || loop.Position is not { } position || position.CompareTo(lastCommitted) >= 0,
            ct
        ))).ConfigureAwait(false);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(processorLoops.Select(loop => Run(loop, stoppingToken)));

    private async Task Run(ProcessorLoop loop, CancellationToken ct)
    {
        var (processor, signal) = (loop.Processor, loop.Signal);
        var owned = false;
        var handledTypeNames = processor.MessageTypes.SelectMany(serializer.TypeNamesOf).ToHashSet();
        var retry = RetryFor(processor.Name);

        while (!ct.IsCancellationRequested)
        {
            var (iteration, woken) = signal.Begin();
            bool idle;
            var failed = false;
            try
            {
                var checkpoint = owned
                    ? await processors.Heartbeat(dataSource, processor.Name, options.InstanceId, ct).ConfigureAwait(false)
                    : await processors.Claim(dataSource, processor.Name, options.InstanceId, processor.Start,
                        options.LockTimeout, ct).ConfigureAwait(false);
                owned = checkpoint != null;

                var batch = checkpoint is { } stored
                    ? await processors.Poll(dataSource, stored, options.BatchSize, ct).ConfigureAwait(false)
                    : [];

                if (batch.Count > 0)
                    await Process(processor, signal, handledTypeNames, retry, checkpoint!.Value, batch, ct)
                        .ConfigureAwait(false);

                loop.Position = owned ? batch.Count > 0 ? batch[^1].Checkpoint : checkpoint : null;
                idle = batch.Count < options.BatchSize;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (CheckpointMovedException)
            {
                idle = false;
            }
            catch (Exception failure)
            {
                logger.LogError(failure, "Processor '{Processor}' failed to poll; it tries again", processor.Name);
                idle = false;
                failed = true;
            }

            signal.End(iteration, idle);

            if (idle || failed)
                await signal.Wait(options.PollInterval, woken, ct).ConfigureAwait(false);
        }

        if (owned)
            await processors.Release(dataSource, processor.Name, options.InstanceId, CancellationToken.None)
                .ConfigureAwait(false);
    }

    private async Task Process(
        OutboxProcessor processor,
        CatchUpSignal signal,
        IReadOnlySet<string> handledTypeNames,
        ResiliencePipeline retry,
        Checkpoint stored,
        IReadOnlyList<StoredMessage> batch,
        CancellationToken ct
    )
    {
        foreach (var message in batch)
        {
            if (handledTypeNames.Count > 0 && !handledTypeNames.Contains(message.Message.MessageType))
                continue;

            await Handle(processor, signal, retry, stored, message, ct).ConfigureAwait(false);
            stored = message.Checkpoint;
        }

        var last = batch[^1].Checkpoint;
        if (last == stored)
            return;

        await using var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        await processors.Store(connection, transaction, processor.Name, options.InstanceId, stored, last, ct)
            .ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
    }

    private async Task Handle(
        OutboxProcessor processor,
        CatchUpSignal signal,
        ResiliencePipeline retry,
        Checkpoint stored,
        StoredMessage message,
        CancellationToken ct
    )
    {
        var attempts = 0;
        var failed = false;
        try
        {
            await retry.ExecuteAsync(token =>
            {
                if (++attempts > FailedAfterAttempts)
                {
                    if (!failed)
                        EventStoreObservations.SubscriptionFailed(processor.Name);
                    failed = true;
                    signal.StillFailing();
                }

                return new ValueTask(HandleInTransaction(processor, stored, message, token));
            }, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (FailsForGood(failure))
        {
            DeadLetterCount.Add(message.Message.MessageType, processor.Name);
            logger.LogError(
                failure,
                "Processor '{Processor}' dead-lettered the message at {Position} after {Attempts} attempts; it goes on with the next one",
                processor.Name,
                message.Checkpoint.GlobalPosition,
                FailedAfterAttempts
            );

            await using var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
            await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
            await processors.DeadLetter(connection, transaction, message.Checkpoint.GlobalPosition, processor.Name,
                failure.Message, ct).ConfigureAwait(false);
            await processors.Store(connection, transaction, processor.Name, options.InstanceId, stored,
                message.Checkpoint, ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            if (failed)
                EventStoreObservations.SubscriptionRecovered(processor.Name);
        }
    }

    private async Task HandleInTransaction(
        OutboxProcessor processor,
        Checkpoint stored,
        StoredMessage message,
        CancellationToken ct
    )
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        await using var scope = services.CreateAsyncScope();

        try
        {
            var handled = message.Message.Read(serializer);
            var metadata = message.Message.ToMetadata(message.Checkpoint.GlobalPosition);

            await MessageContext.Handle(
                $"handle {handled.GetType().Name}",
                metadata,
                () => processor.Handle(
                    new ProcessorMessage(MessageEnvelope.From(handled, metadata), connection, transaction,
                        scope.ServiceProvider),
                    ct
                )
            ).ConfigureAwait(false);

            await processors.Store(connection, transaction, processor.Name, options.InstanceId, stored,
                message.Checkpoint, ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            EventStoreObservations.Delivered(processor.Name, message.Created);
        }
    }

    private ResiliencePipeline RetryFor(string processor) =>
        new ResiliencePipelineBuilder { TimeProvider = clock }
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = args => ValueTask.FromResult(
                    args.Outcome.Exception is { } failure and not CheckpointMovedException
                    && !args.Context.CancellationToken.IsCancellationRequested
                    && !(args.AttemptNumber + 1 >= FailedAfterAttempts && FailsForGood(failure))
                ),
                MaxRetryAttempts = int.MaxValue,
                BackoffType = DelayBackoffType.Exponential,
                Delay = options.RetryInterval,
                MaxDelay = options.RetryInterval * 2,
                UseJitter = true,
                OnRetry = args =>
                {
                    logger.LogError(
                        args.Outcome.Exception,
                        "Processor '{Processor}' failed; it continues from its checkpoint in {Delay} ms",
                        processor,
                        (long)args.RetryDelay.TotalMilliseconds
                    );
                    if (args.AttemptNumber + 1 == FailedAfterAttempts)
                        logger.LogError(
                            args.Outcome.Exception,
                            "Processor '{Processor}' is failed after {Attempts} attempts; it keeps retrying the message",
                            processor,
                            FailedAfterAttempts
                        );
                    return default;
                }
            })
            .Build();

    private sealed class ProcessorLoop(OutboxProcessor processor, CatchUpSignal signal)
    {
        public OutboxProcessor Processor { get; } = processor;

        public CatchUpSignal Signal { get; } = signal;

        public Checkpoint? Position { get; set; }
    }

    private static bool FailsForGood(Exception failure)
    {
        for (var current = failure; current != null; current = current.InnerException)
            if (current is UnreadableMessageException or PostgresException { IsTransient: false })
                return true;

        return false;
    }
}
