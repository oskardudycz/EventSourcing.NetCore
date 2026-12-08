using Core.Commands;
using Core.Events;
using Core.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Ogooreck.API;

namespace Core.Testing.Messaging;

public sealed class MessageFaultsPlugin(MessageFaults faults): ISpecificationPlugin
{
    public void Register(SpecificationPluginRegistration registration)
    {
        registration.Services(services => AddMessageFaults(services, faults));
        registration.CatchUp(ct =>
            registration.AppServices.GetRequiredService<FaultyMessageBus>().WhenDelayedMessagesSent(ct));
    }

    private static void AddMessageFaults(IServiceCollection services, MessageFaults faults)
    {
        var transport = services.Last(service => service.ServiceType == typeof(IMessageBus));

        services
            .AddSingleton(sp => new FaultyMessageBus((IMessageBus)Resolve(sp, transport), faults))
            .RemoveAll<IMessageBus>()
            .RemoveAll<IEventBus>()
            .RemoveAll<ICommandBus>()
            .AddSingleton<IMessageBus>(sp => sp.GetRequiredService<FaultyMessageBus>())
            .AddSingleton<IEventBus>(sp => sp.GetRequiredService<FaultyMessageBus>())
            .AddSingleton<ICommandBus>(sp => sp.GetRequiredService<FaultyMessageBus>());

        var subscriptions = services.Where(service => service.ServiceType == typeof(MessageSubscription)).ToList();
        foreach (var descriptor in subscriptions)
        {
            var subscription = (MessageSubscription)descriptor.ImplementationInstance!;
            services.Remove(descriptor);
            services.AddSingleton(subscription with
            {
                Handle = async (sp, envelope, ct) =>
                {
                    await sp.GetRequiredService<FaultyMessageBus>().HoldWhenSlow(envelope, ct).ConfigureAwait(false);
                    await subscription.Handle(sp, envelope, ct).ConfigureAwait(false);
                }
            });
        }
    }

    private static object Resolve(IServiceProvider sp, ServiceDescriptor descriptor) =>
        descriptor.ImplementationInstance
        ?? descriptor.ImplementationFactory?.Invoke(sp)
        ?? ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
}
