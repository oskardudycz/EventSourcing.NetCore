using Core.Messaging.Faults;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;

namespace Core.Testing.Messaging;

public sealed class MessageFaultsPlugin(MessageFaults faults): ISpecificationPlugin
{
    public void Register(SpecificationPluginRegistration registration)
    {
        registration.Services(services => services.AddMessageFaults(faults));
        registration.CatchUp(ct =>
            registration.AppServices.GetRequiredService<FaultyMessageBus>().WhenDelayedMessagesSent(ct));
    }
}
