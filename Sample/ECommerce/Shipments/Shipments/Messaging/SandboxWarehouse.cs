namespace Shipments.Messaging;

public class SandboxWarehouse
{
    public const string Carrier = "Sandbox Express";

    public enum Fault
    {
        Unreachable,
        StockCheckFails,
        TooLongTrackingNumbers
    }

    public IReadOnlyList<string> RequestsFor(ShipmentId shipmentId) => throw new NotImplementedException();
}
