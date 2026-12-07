namespace Core.Events.External;

public class NulloExternalEventProducer: IExternalEventProducer
{
    public Task Publish(IMessageEnvelope @event, CancellationToken ct) => Task.CompletedTask;
}
