using Core.Events;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace Core.KurrentDB.Subscriptions.Batch;

public class EventHandlersProcessor(IServiceScopeFactory scopeFactory): IMessageProcessor
{
    public bool CanHandle(Type messageType) => true;

    public async Task Handle(IMessageEnvelope[] messages, CancellationToken ct)
    {
        foreach (var envelope in messages)
        {
            await MessageContext.Handle($"handle {envelope.Message.GetType().Name}", envelope.Metadata, async () =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();

                await MessageProcessor.Handle(scope.ServiceProvider, envelope, ct).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }
    }
}
