using System.Diagnostics;
using Core.Messaging;
using Core.Testing.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Ogooreck.API;
using Shouldly;
using Xunit;
using static Core.Testing.Messaging.MessageBusTests;
using static Core.Testing.Messaging.MessageFaults;
using static Ogooreck.API.ApiSpecification;

namespace Core.Tests.Messaging;

public class InMemoryMessageFaultsTests: MessageFaultsTests
{
    private ApiSpecification<InMemoryMessageFaultsTests>? app;

    protected override void AddBus(IServiceCollection services, IReadOnlyList<Listener> listeners) =>
        services.AddSingleton<IMessageBus, InMemoryMessageBus>();

    protected override async Task<IMessageBus> Start(IServiceCollection services, MessageFaultsPlugin faults)
    {
        var appServices = new AppServices();
        app = BusTestApp<InMemoryMessageFaultsTests>.Specification(services).Use(faults).Use(appServices);
        await Step(_ => Task.CompletedTask);

        return appServices.Services.GetRequiredService<IMessageBus>();
    }

    protected override Task Step(Func<CancellationToken, Task> action) =>
        app!.Given().When(Action(step => action(step.CancellationToken))).Then([], Ct);

    [Fact]
    public async Task RemovingTheTraceContextStartsANewTraceThatKeepsTheCorrelationAndTheCustomer()
    {
        Faults.SwitchOn(new RemoveTraceContext(MessageMatch.Of(typeof(OrderPlaced), Customer)));
        var publisherTrace = default(ActivityTraceId);

        await Step(async ct =>
        {
            using var publisher = new Activity("publisher").Start();
            publisherTrace = publisher.TraceId;
            using var handling = MessageContext.Handling(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
            using (MessageContext.ForCustomer(OtherCustomer))
                await Bus.Publish([new OrderPlaced("order-1")], ct);
            using (MessageContext.ForCustomer(Customer))
                await Bus.Publish([new OrderPlaced("order-2")], ct);
        });

        Handled.Count.ShouldBe(2);
        var first = Handled.First().Metadata;
        var last = Handled.Last().Metadata;
        first.PropagationContext!.Value.ActivityContext.TraceId.ShouldBe(publisherTrace);
        last.PropagationContext.ShouldBeNull();
        last.CustomerId.ShouldBe(Customer);
        last.CorrelationId.ShouldBe(first.CorrelationId);
    }

    public override async ValueTask DisposeAsync()
    {
        if (app != null)
            await app.DisposeAsync();
        await base.DisposeAsync();
    }
}
