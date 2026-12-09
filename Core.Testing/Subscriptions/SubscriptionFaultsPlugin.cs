using Core.Marten.Subscriptions.Faults;
using Ogooreck.API;

namespace Core.Testing.Subscriptions;

public sealed class SubscriptionFaultsPlugin(SubscriptionFaults faults): ISpecificationPlugin
{
    public void Register(SpecificationPluginRegistration registration) =>
        registration.Services(services => services.AddSubscriptionFaults(faults));
}
