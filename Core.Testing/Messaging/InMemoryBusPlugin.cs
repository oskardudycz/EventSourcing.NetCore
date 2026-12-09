using System.Diagnostics;
using Core.Commands;
using Core.Events;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;

namespace Core.Testing.Messaging;

public sealed class InMemoryBusPlugin: ISpecificationPlugin
{
    private readonly bool receiving;

    private InMemoryBusPlugin(bool receiving) => this.receiving = receiving;

    public static InMemoryBusPlugin PublishingThroughTheBus() => new(false);

    public static InMemoryBusPlugin ReceivingFromOtherModules() => new(true);

    public void Register(SpecificationPluginRegistration registration)
    {
        var published = new Recorded<Observed>();

        registration.Services(services => services
            .AddSingleton(sp => new RecordingMessageBus(sp.GetRequiredService<InMemoryMessageBus>(), published))
            .AddSingleton<IMessageBus>(sp => sp.GetRequiredService<RecordingMessageBus>())
            .AddSingleton<IEventBus>(sp => sp.GetRequiredService<RecordingMessageBus>())
            .AddSingleton<ICommandBus>(sp => sp.GetRequiredService<RecordingMessageBus>()));
        registration.Recording(published, observed => observed, _ => Task.CompletedTask);

        registration.Publishing(async (request, ct) =>
        {
            using var activity = new Activity("publish").SetParentId(request.Traceparent).Start();

            var bus = registration.AppServices.GetRequiredService<InMemoryMessageBus>();

            if (!receiving)
            {
                await bus.Publish(request.Messages, ct).ConfigureAwait(false);
                return;
            }

            foreach (var message in request.Messages)
                await bus.Receive(message, ct).ConfigureAwait(false);
        });
    }

    private sealed class RecordingMessageBus(IMessageBus bus, Recorded<Observed> published)
        : IMessageBus, IEventBus, ICommandBus
    {
        public Task Publish(IReadOnlyList<object> messages, CancellationToken ct)
        {
            foreach (var message in messages)
                published.Add(new Observed(message, Activity.Current?.Id));

            return bus.Publish(messages, ct);
        }

        Task IEventBus.Publish(IMessageEnvelope @event, CancellationToken ct) =>
            Publish([@event.Message], ct);

        Task ICommandBus.Send<TCommand>(TCommand command, CancellationToken ct) =>
            Publish([command], ct);
    }
}
