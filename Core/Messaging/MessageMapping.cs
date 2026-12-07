using System.Text.Json;
using System.Text.Json.Nodes;

namespace Core.Messaging;

public delegate object MessageTransformer(byte[] json, JsonSerializerOptions options);

public class MessageMapping
{
    internal record OldName(string TypeName, Type CurrentType, MessageTransformer Transformer);

    private readonly List<string> trustedNamespaces = [];
    private readonly List<(string TypeName, Type Type)> explicitNames = [];
    private readonly List<OldName> oldNames = [];

    internal IReadOnlyList<string> TrustedNamespaces => trustedNamespaces;
    internal IReadOnlyList<(string TypeName, Type Type)> ExplicitNames => explicitNames;
    internal IReadOnlyList<OldName> OldNames => oldNames;

    public MessageMapping Trust(params string[] namespaces)
    {
        trustedNamespaces.AddRange(namespaces);
        return this;
    }

    public MessageMapping Register<TMessage>(string typeName) => Register(typeName, typeof(TMessage));

    public MessageMapping Register(string typeName, Type messageType)
    {
        explicitNames.Add((typeName, messageType));
        return this;
    }

    public MessageMapping Register<TOldMessage, TMessage>(string oldTypeName, Func<TOldMessage, TMessage> transform)
        where TMessage : notnull
    {
        oldNames.Add(new OldName(oldTypeName, typeof(TMessage),
            (json, options) => transform(JsonSerializer.Deserialize<TOldMessage>(json, options)!)));
        return this;
    }

    public MessageMapping Register<TMessage>(string oldTypeName, Func<JsonNode, TMessage> transformJson)
        where TMessage : notnull
    {
        oldNames.Add(new OldName(oldTypeName, typeof(TMessage),
            (json, _) => transformJson(JsonNode.Parse(json)!)));
        return this;
    }
}
