namespace Orders.Messaging;

public record OrderId(string Value)
{
    public string Tail => Value.Split(':', 4)[3];

    public static OrderId DerivedFrom(string sourceUrn)
    {
        var segments = sourceUrn.Split(':', 4);

        return new OrderId($"urn:{segments[1]}:order:{segments[3]}");
    }

    public override string ToString() => Value;
}
