namespace Shipments.Packages.Events.External;

internal class ProductWasOutOfStock(Guid orderId, DateTime availabilityCheckedAt)
{
    public Guid OrderId { get; } = orderId;

    public DateTime AvailabilityCheckedAt { get; } = availabilityCheckedAt;
}
