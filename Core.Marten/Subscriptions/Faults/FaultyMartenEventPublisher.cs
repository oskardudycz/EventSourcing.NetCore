using JasperFx.Events;
using Microsoft.Extensions.Logging;
using MessageMetadata = Core.Events.MessageMetadata;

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

    protected override Task Process(
        IServiceProvider services,
        IEvent @event,
        MessageMetadata metadata,
        CancellationToken ct
    ) =>
        faults.Around(Name, @event, () => base.Process(services, @event, metadata, ct));
}
