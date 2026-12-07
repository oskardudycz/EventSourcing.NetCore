using Core.Events;
using Core.Events.External;

namespace Core.Testing;

public class DummyExternalEventProducer: IExternalEventProducer
{
    public IList<object> PublishedEvents { get; } = new List<object>();

    public Task Publish(IMessageEnvelope @event, CancellationToken ct)
    {
        PublishedEvents.Add(@event.Message);

        return Task.CompletedTask;
    }
}
