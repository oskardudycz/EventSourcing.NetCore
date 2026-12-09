using Core.Messaging;
using Microsoft.Extensions.Logging;
using Npgsql;
using Polly;
using Polly.Retry;

namespace Core.PostgreSQL.PublishAndDelete;

public class OutboxPublisher(
    IMessageBus bus,
    MessageSerializer serializer,
    OutboxTable table,
    PublishAndDeleteOutboxOptions options,
    TimeProvider clock,
    ILogger<OutboxPublisher> logger
)
{
    public const string DeadLetterProcessor = "publish";

    private ResiliencePipeline Retry => field ??= new ResiliencePipelineBuilder { TimeProvider = clock }
        .AddRetry(new RetryStrategyOptions
        {
            ShouldHandle = args => ValueTask.FromResult(
                args.Outcome.Exception is { } failure
                && !args.Context.CancellationToken.IsCancellationRequested
                && args.AttemptNumber + 1 < options.RetryPolicy.For(failure).Attempts
            ),
            MaxRetryAttempts = int.MaxValue,
            Delay = TimeSpan.Zero
        })
        .Build();

    public Task<bool> PublishCommitted(
        OutboxMessage row,
        object message,
        NpgsqlConnection connection,
        CancellationToken ct
    ) =>
        Publish(row, () => message, connection, null, ct);

    public Task<bool> PublishLeftover(
        OutboxMessage row,
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        CancellationToken ct
    ) =>
        Publish(row, () => row.Read(serializer), connection, transaction, ct);

    private async Task<bool> Publish(
        OutboxMessage row,
        Func<object> read,
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        CancellationToken ct
    )
    {
        var attempts = 0;
        try
        {
            await Retry.ExecuteAsync(async token =>
            {
                attempts++;
                var message = read();
                await MessageContext.Handle(
                    $"publish {message.GetType().Name}",
                    row.ToMetadata(),
                    () => bus.Publish([message], token)
                ).ConfigureAwait(false);
            }, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (!ct.IsCancellationRequested)
        {
            if (options.RetryPolicy.For(failure).DeadLetters)
            {
                logger.LogError(
                    failure,
                    "Outbox dead-lettered message {MessageId} of type {MessageType} after {Attempts} attempts",
                    row.MessageId,
                    row.MessageType,
                    attempts
                );
                await table.DeadLetter(connection, transaction, row.MessageId, DeadLetterProcessor,
                    failure.Message, ct).ConfigureAwait(false);
                DeadLetterCount.Add(row.MessageType, DeadLetterProcessor);
            }
            else
                logger.LogError(
                    failure,
                    "Outbox failed to publish message {MessageId} of type {MessageType} after {Attempts} attempts; it stays for the sweep",
                    row.MessageId,
                    row.MessageType,
                    attempts
                );

            return false;
        }

        await table.Delete(connection, transaction, row.MessageId, ct).ConfigureAwait(false);
        return true;
    }
}
