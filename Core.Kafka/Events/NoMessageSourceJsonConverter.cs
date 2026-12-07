using System.Text.Json;
using System.Text.Json.Serialization;
using Core.Messaging;

namespace Core.Kafka.Events;

public class NoMessageSourceJsonConverter: JsonConverter<MessageSource>
{
    public override bool HandleNull => true;

    public override MessageSource Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        reader.Skip();
        return new MessageSource.Unrouted();
    }

    public override void Write(Utf8JsonWriter writer, MessageSource value, JsonSerializerOptions options) =>
        writer.WriteNullValue();
}
