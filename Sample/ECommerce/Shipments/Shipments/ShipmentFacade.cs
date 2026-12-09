using Core.Commands;
using Core.Marten.Commands;
using Shipments.Messaging;

namespace Shipments;

public class ShipmentFacade(
    CommandHandler<string, Shipment, ShipmentEvent> commandHandler,
    Func<ShipmentId, ProductItem, bool> isProductAvailable,
    TimeProvider timeProvider
):
    ICommandHandler<ReserveStock>,
    ICommandHandler<RequestFulfillment>,
    ICommandHandler<ConfirmPackageSent>,
    ICommandHandler<RejectFulfillment>,
    ICommandHandler<DeliverPackage>,
    ICommandHandler<ReleaseStock>
{
    public Task Handle(ReserveStock command, CancellationToken ct)
    {
        var shipmentId = ShipmentId.DerivedFrom(command.ReferenceId);
        var decided = command with
        {
            ProductsAvailable = command.ProductItems.All(productItem => isProductAvailable(shipmentId, productItem)),
            Now = timeProvider.GetUtcNow()
        };

        return commandHandler.Handle(shipmentId.Value, decided, ShipmentDecider.ReserveStock, ct);
    }

    public Task Handle(RequestFulfillment command, CancellationToken ct) =>
        commandHandler.Handle(command.ShipmentId, command with { Now = timeProvider.GetUtcNow() },
            ShipmentDecider.RequestFulfillment, ct);

    public Task Handle(ConfirmPackageSent command, CancellationToken ct) =>
        commandHandler.HandleForTheCustomerOfTheStream(command.ShipmentId, command with { Now = timeProvider.GetUtcNow() },
            ShipmentDecider.ConfirmSent, ct);

    public Task Handle(RejectFulfillment command, CancellationToken ct) =>
        commandHandler.HandleForTheCustomerOfTheStream(command.ShipmentId, command with { Now = timeProvider.GetUtcNow() },
            ShipmentDecider.RejectFulfillment, ct);

    public Task Handle(DeliverPackage command, CancellationToken ct) =>
        commandHandler.HandleForTheCustomerOfTheStream(command.ShipmentId, command with { Now = timeProvider.GetUtcNow() },
            ShipmentDecider.Deliver, ct);

    public Task Handle(ReleaseStock command, CancellationToken ct) =>
        commandHandler.Handle(command.ShipmentId, command with { Now = timeProvider.GetUtcNow() },
            ShipmentDecider.ReleaseStock, ct);
}
