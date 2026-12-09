using Core.PostgreSQL.OffsetBased;
using Core.PostgreSQL.PublishAndDelete;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Ogooreck.API;

namespace Core.Testing.Messaging;

public sealed class OutboxPlugin(FakeTimeProvider clock): ISpecificationPlugin
{
    public void Register(SpecificationPluginRegistration registration)
    {
        registration.Services(services => services.AddSingleton<TimeProvider>(clock));
        registration.CatchUp(ct => Task.WhenAll(
            registration.AppServices.GetService<OutboxProcessors>()?.CaughtUp(ct) ?? Task.CompletedTask,
            registration.AppServices.GetService<OutboxSweepService>()?.CaughtUp(ct) ?? Task.CompletedTask
        ));
    }
}
