using Core.Messaging;

namespace Core.Events;

public class EventTypeMapper
{
    private readonly HashSet<string> trustedNamespaces = [];
    private readonly Dictionary<string, Type> typesByExplicitName = new();
    private readonly Dictionary<Type, string> explicitNamesByType = new();
    private readonly Dictionary<string, MessageMapping.OldName> oldNames = new();
    private readonly ConcurrentDictionary<string, Type?> trustedTypes = new();

    public EventTypeMapper(IEnumerable<MessageMapping> mappings)
    {
        foreach (var mapping in mappings)
        {
            trustedNamespaces.UnionWith(mapping.TrustedNamespaces);
            foreach (var (typeName, type) in mapping.ExplicitNames)
                AddExplicitName(typeName, type);
            foreach (var oldName in mapping.OldNames)
                oldNames[oldName.TypeName] = oldName;
        }
    }

    public string ToName<TMessage>() => ToName(typeof(TMessage));

    public string ToName(Type messageType) =>
        explicitNamesByType.GetValueOrDefault(messageType) ?? messageType.FullName!;

    public IReadOnlySet<string> NamesOf(Type messageType)
    {
        var names = new HashSet<string> { ToName(messageType) };
        names.UnionWith(oldNames.Values.Where(oldName => oldName.CurrentType == messageType)
            .Select(oldName => oldName.TypeName));
        return names;
    }

    public Type? ToType(string typeName)
    {
        if (typesByExplicitName.TryGetValue(typeName, out var type))
            return type;

        if (oldNames.TryGetValue(typeName, out var oldName))
            return oldName.CurrentType;

        return trustedTypes.GetOrAdd(typeName, TrustedTypeOf);
    }

    public MessageTransformer? TransformerOf(string typeName) =>
        oldNames.GetValueOrDefault(typeName)?.Transformer;

    private void AddExplicitName(string typeName, Type messageType)
    {
        if (typesByExplicitName.TryGetValue(typeName, out var existing) && existing != messageType)
            throw new InvalidOperationException(
                $"The type name '{typeName}' is mapped to both {existing.FullName} and {messageType.FullName}");

        typesByExplicitName[typeName] = messageType;
        explicitNamesByType[messageType] = typeName;
    }

    private Type? TrustedTypeOf(string typeName)
    {
        var outerTypeName = typeName.Split('+')[0];
        var lastDot = outerTypeName.LastIndexOf('.');

        if (lastDot < 0 || !trustedNamespaces.Contains(outerTypeName[..lastDot]))
            return null;

        return AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(typeName, false))
            .FirstOrDefault(type => type != null);
    }
}
