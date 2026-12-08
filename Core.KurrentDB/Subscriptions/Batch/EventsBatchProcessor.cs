using Core.Events;
using Core.KurrentDB.Serialization;
using Core.KurrentDB.Subscriptions.Checkpoints;
using Core.Messaging;
using KurrentDB.Client;
using Microsoft.Extensions.Logging;

namespace Core.KurrentDB.Subscriptions.Batch;

public record BatchProcessingOptions(
    string SubscriptionId,
    bool IgnoreDeserializationErrors,
    IMessageProcessor[] Processors
);

public class EventsBatchProcessor(
    KurrentDBSerializer serializer,
    ILogger<EventsBatchProcessor> logger
)
{
    public async Task Handle(
        ResolvedEvent[] resolvedEvents,
        BatchProcessingOptions options,
        CancellationToken ct
    )
    {
        var events = TryDeserializeEvents(resolvedEvents, options.IgnoreDeserializationErrors);

        foreach (var processor in options.Processors)
        {
            var handled = events.Where(@event => processor.CanHandle(@event.Message.GetType())).ToArray();
            if (handled.Length == 0)
                continue;

            await MessageContext.ProcessBatch(processor.Kind, processor.Name, handled,
                () => processor.Handle(handled, ct)).ConfigureAwait(false);
        }
    }

    private IMessageEnvelope[] TryDeserializeEvents(
        ResolvedEvent[] resolvedEvents,
        bool ignoreDeserializationErrors
    )
    {
        List<IMessageEnvelope> result = [];

        foreach (var resolvedEvent in resolvedEvents)
        {
            if (IsEventWithEmptyData(resolvedEvent) || IsCheckpointEvent(resolvedEvent))
                continue;

            var eventEnvelope = serializer.ToMessageEnvelope(resolvedEvent);

            if (eventEnvelope == null)
            {
                // That can happen if we're sharing database between modules.
                // If we're subscribing to all and not filtering out events from other modules,
                // then we might get events that are from other module and we might not be able to deserialize them.
                // In that case it's safe to ignore deserialization error.
                // You may add more sophisticated logic checking if it should be ignored or not.
                logger.LogWarning("Couldn't deserialize event with {EventType} and id: {EventId}",
                    resolvedEvent.Event.EventType, resolvedEvent.Event.EventId);

                if (!ignoreDeserializationErrors)
                {
                    throw new InvalidOperationException(
                        $"Unable to deserialize event {resolvedEvent.Event.EventType} with id: {resolvedEvent.Event.EventId}"
                    );
                }

                continue;
            }

            result.Add(eventEnvelope);
        }

        return result.ToArray();
    }

    private bool IsEventWithEmptyData(ResolvedEvent resolvedEvent)
    {
        if (resolvedEvent.Event.Data.Length != 0)
            return false;

        logger.LogInformation("Event without data received");
        return true;
    }

    private bool IsCheckpointEvent(ResolvedEvent resolvedEvent)
    {
        if (resolvedEvent.Event.EventType != serializer.TypeNameOf(typeof(CheckpointStored)))
            return false;

        logger.LogInformation("Checkpoint event - ignoring");
        return true;
    }
}
