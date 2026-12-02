namespace Orders.Api.Tests.CustomerOrders;

public record PaymentId(string Value)
{
    public string Tail => Value.Split(':', 4)[3];

    public static PaymentId DerivedFrom(string sourceUrn) => DerivedFrom(sourceUrn, 1);

    public static PaymentId DerivedFrom(string sourceUrn, int attempt)
    {
        var segments = sourceUrn.Split(':', 4);
        var tail = attempt == 1 ? segments[3] : $"{segments[3]}-{attempt}";

        return new PaymentId($"urn:{segments[1]}:payment:{tail}");
    }

    public override string ToString() => Value;
}
