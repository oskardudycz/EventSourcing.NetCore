using System.Text.Json;

namespace Core.Messaging;

public class MessageSerializer(MessageTypeMapper typeMapper)
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new UtcInstantJsonConverter() }
    };

    public MessageTypeMapper TypeMapper => typeMapper;

    public string TypeNameOf(Type messageType) => typeMapper.ToName(messageType);

    public IReadOnlySet<string> TypeNamesOf(Type messageType) => typeMapper.NamesOf(messageType);

    public bool IsKnown(string typeName) => typeMapper.ToType(typeName) != null;

    public byte[] Write(object message) => JsonSerializer.SerializeToUtf8Bytes(message, message.GetType(), JsonOptions);

    public object Read(string typeName, byte[] body)
    {
        try
        {
            var transformer = typeMapper.TransformerOf(typeName);
            if (transformer != null)
                return transformer(body, JsonOptions);

            return JsonSerializer.Deserialize(body, TypeOf(typeName), JsonOptions)
                   ?? throw new UnreadableMessageException(typeName, "the body is null");
        }
        catch (UnreadableMessageException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new UnreadableMessageException(typeName, exception);
        }
    }

    private Type TypeOf(string typeName) =>
        typeMapper.ToType(typeName)
        ?? throw new UnreadableMessageException(
            typeName, "no type is mapped to this type name, or its namespace is not trusted");
}
