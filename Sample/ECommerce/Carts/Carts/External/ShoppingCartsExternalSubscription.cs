using Carts.Messaging;
using Core.Marten;
using Core.Marten.Subscriptions;
using JasperFx.Events;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MessageMetadata = Core.Events.MessageMetadata;

namespace Carts.External;

public class ShoppingCartsExternalSubscription(
    IServiceProvider serviceProvider,
    MartenConfig config,
    ILogger<MartenEventPublisher> logger
): MartenEventPublisher(serviceProvider, config, logger)
{
    protected override Task Process(
        IServiceProvider services,
        IEvent @event,
        MessageMetadata metadata,
        CancellationToken ct
    ) =>
        @event is IEvent<ShoppingCartEvent.ShoppingCartCheckedOut> checkedOut
            ? services.GetRequiredService<ShoppingCartExternalEventForwarder>()
                .Handle(checkedOut, services.GetRequiredService<IQuerySession>().Events, ct)
            : Task.CompletedTask;
}
