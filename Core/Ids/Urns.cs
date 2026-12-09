namespace Core.Ids;

public static class Urns
{
    private const string Prefix = "urn";
    private const char Separator = ':';
    private const int SegmentCount = 4;

    public static string Of(string? @namespace, string? type, Guid? tail) =>
        Of(@namespace, type, tail?.ToString());

    public static string Of(string? @namespace, string? type, string? tail) =>
        string.Join(Separator, Prefix, Required(@namespace, "namespace"), Required(type, "type"), Required(tail, "tail"));

    public static string Derive(string urn, string type) =>
        Of(NamespaceOf(urn), type, TailOf(urn));

    public static string RequireType(string urn, string type)
    {
        var actual = TypeOf(urn);

        if (actual != type)
            throw new ArgumentException($"Urn has to be of type '{type}', but was '{actual}': '{urn}'");

        return urn;
    }

    public static string RoutingKeyOf(string urn) =>
        string.Join('.', NamespaceOf(urn), TypeOf(urn), TailOf(urn));

    public static string NamespaceOf(string? urn) => SegmentsOf(urn)[1];

    public static string TypeOf(string? urn) => SegmentsOf(urn)[2];

    public static string TailOf(string? urn) => SegmentsOf(urn)[3];

    private static string[] SegmentsOf(string? urn)
    {
        if (string.IsNullOrWhiteSpace(urn))
            throw new ArgumentException($"Urn cannot be null or blank, but was: '{urn}'");

        var segments = urn.Split(Separator, SegmentCount);

        if (segments.Length < SegmentCount || segments[0] != Prefix)
            throw new ArgumentException($"Urn has to be 'urn:<namespace>:<type>:<tail>', but was: '{urn}'");

        return segments;
    }

    private static string Required(string? segment, string name) =>
        string.IsNullOrWhiteSpace(segment)
            ? throw new ArgumentException($"Urn {name} cannot be null or blank, but was: '{segment}'")
            : segment;
}
