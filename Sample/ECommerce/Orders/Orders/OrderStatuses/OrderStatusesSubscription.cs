using Core.Marten;
using Core.Marten.Subscriptions;
using Core.Marten.Subscriptions.Faults;
using JasperFx.Events;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MessageMetadata = Core.Events.MessageMetadata;

namespace Orders.OrderStatuses;

public class OrderStatusesSubscription(
    IServiceProvider serviceProvider,
    MartenConfig config,
    ILogger<MartenEventPublisher> logger,
    SubscriptionFaults? faults = null
): MartenEventPublisher(serviceProvider, config, logger)
{
    protected override Task Process(
        IServiceProvider services,
        IEvent @event,
        MessageMetadata metadata,
        CancellationToken ct
    ) =>
        faults?.Around(Name, @event, () => Store(services, @event, ct)) ?? Store(services, @event, ct);

    private static async Task Store(IServiceProvider services, IEvent @event, CancellationToken ct)
    {
        await using var session = services.GetRequiredService<IDocumentStore>().LightweightSession();
        var current = await session.LoadAsync<OrderStatusDocument>(@event.StreamKey!, ct);
        if (current != null && current.Version >= @event.Version)
            return;

        if (OrderStatusProjection.Evolve(current, @event.Data) is not { } status)
            return;

        session.Store(status with { Version = @event.Version });
        await session.SaveChangesAsync(ct);
    }
}
