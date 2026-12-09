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
    ILogger<OutboxPublisher> logger
)
{
    public const string DeadLetterProcessor = "publish";

    private ResiliencePipeline Retry => field ??= new ResiliencePipelineBuilder()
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

    public async Task<bool> Publish(
        OutboxMessage message,
        object? deserialized,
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
                var toPublish = deserialized ?? message.Read(serializer);
                await MessageContext.Handle(
                    $"publish {toPublish.GetType().Name}",
                    message.ToMetadata(),
                    () => bus.Publish([toPublish], token)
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
                    message.MessageId,
                    message.MessageType,
                    attempts
                );
                await table.DeadLetter(connection, transaction, message.MessageId, DeadLetterProcessor,
                    failure.Message, ct).ConfigureAwait(false);
                DeadLetterCount.Add(message.MessageType, DeadLetterProcessor);
            }
            else
                logger.LogError(
                    failure,
                    "Outbox failed to publish message {MessageId} of type {MessageType} after {Attempts} attempts; it stays for the sweep",
                    message.MessageId,
                    message.MessageType,
                    attempts
                );

            return false;
        }

        await table.Delete(connection, transaction, message.MessageId, ct).ConfigureAwait(false);
        return true;
    }
}
