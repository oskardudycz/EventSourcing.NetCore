using JasperFx.Events;
using Microsoft.Extensions.Logging;

namespace Core.Marten.Subscriptions.Faults;

public class FaultyMartenEventPublisher: MartenEventPublisher
{
    private readonly SubscriptionFaults faults;

    public FaultyMartenEventPublisher(
        IServiceProvider serviceProvider,
        MartenConfig config,
        ILogger<MartenEventPublisher> logger,
        SubscriptionFaults faults
    ) : base(serviceProvider, config, logger)
    {
        this.faults = faults;
        Name = nameof(MartenEventPublisher);
    }

    protected override Task Handle(IEvent @event, CancellationToken ct) =>
        faults.Around(Name, @event, () => base.Handle(@event, ct));
}
