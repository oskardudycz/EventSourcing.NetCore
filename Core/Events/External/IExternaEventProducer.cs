namespace Core.Events.External;

public interface IExternalEventProducer
{
    Task Publish(IMessageEnvelope @event, CancellationToken ct);
}


public class EventBusDecoratorWithExternalProducer(
    IEventBus eventBus,
    IExternalEventProducer externalEventProducer)
    : IEventBus
{
    public async Task Publish(IMessageEnvelope eventEnvelope, CancellationToken ct)
    {
        await eventBus.Publish(eventEnvelope, ct).ConfigureAwait(false);

        if (eventEnvelope.Message is IExternalEvent)
            await externalEventProducer.Publish(eventEnvelope, ct).ConfigureAwait(false);
    }
}
