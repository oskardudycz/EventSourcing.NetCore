namespace Orders.Api.Tests.CustomerOrders;

public record ShipmentId(string Value)
{
    public string Tail => Value.Split(':', 4)[3];

    public static ShipmentId DerivedFrom(string sourceUrn)
    {
        var segments = sourceUrn.Split(':', 4);

        return new ShipmentId($"urn:{segments[1]}:shipment:{segments[3]}");
    }

    public override string ToString() => Value;
}
