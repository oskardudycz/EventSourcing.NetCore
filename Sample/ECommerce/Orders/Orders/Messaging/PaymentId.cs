using Core.Ids;

namespace Orders.Messaging;

internal record PaymentId(string Value)
{
    public string Tail => Urns.TailOf(Value);

    public static PaymentId DerivedFrom(string sourceUrn) => DerivedFrom(sourceUrn, 1);

    public static PaymentId DerivedFrom(string sourceUrn, int attempt)
    {
        var tail = attempt == 1 ? Urns.TailOf(sourceUrn) : $"{Urns.TailOf(sourceUrn)}-{attempt}";

        return new PaymentId(Urns.Of(Urns.NamespaceOf(sourceUrn), "payment", tail));
    }

    public override string ToString() => Value;
}
