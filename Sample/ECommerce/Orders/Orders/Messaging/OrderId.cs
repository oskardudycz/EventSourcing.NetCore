using System.Text.Json;
using System.Text.Json.Serialization;
using Core.Ids;

namespace Orders.Messaging;

[JsonConverter(typeof(OrderIdJsonConverter))]
public record OrderId
{
    private const string Type = "order";

    public OrderId(string value) => Value = Urns.RequireType(value, Type);

    public string Value { get; }

    public string Tail => Urns.TailOf(Value);

    public string Number => Tail[(Tail.LastIndexOf('-') + 1)..];

    public static OrderId Of(Guid id) => new(Urns.Of("ecommerce", Type, id));

    public static OrderId DerivedFrom(string sourceUrn) => new(Urns.Derive(sourceUrn, Type));

    public override string ToString() => Value;
}

public class OrderIdJsonConverter: JsonConverter<OrderId>
{
    public override OrderId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(reader.GetString()!);

    public override void Write(Utf8JsonWriter writer, OrderId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
