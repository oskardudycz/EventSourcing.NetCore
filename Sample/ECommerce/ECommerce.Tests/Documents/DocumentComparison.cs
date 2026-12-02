using System.Text.Json.Nodes;
using Shouldly;

namespace ECommerce.Tests.Documents;

public static class DocumentComparison
{
    private static readonly string[] Methods = ["get", "put", "post", "delete", "patch", "head", "options", "trace"];
    private static readonly string[] ProblemDetailsMembers = ["type", "title", "status", "detail", "instance"];

    public static void OpenApiShouldMatch(JsonNode actual, JsonNode expected) =>
        ShouldBeEqual(NormalizeOpenApi(actual), NormalizeOpenApi(expected), "$");

    public static void AsyncApiShouldMatch(JsonNode actual, JsonNode expected) =>
        ShouldBeEqual(NormalizeAsyncApi(actual), NormalizeAsyncApi(expected), "$");

    private static JsonObject NormalizeOpenApi(JsonNode document)
    {
        var version = document["openapi"]?.GetValue<string>() ?? "";
        var paths = new JsonObject();

        foreach (var (path, pathItem) in Sorted(document["paths"]))
        {
            var operations = new JsonObject();
            foreach (var method in Methods)
            {
                if (pathItem?[method] is not JsonObject operation)
                    continue;

                var operationId = operation["operationId"]?.GetValue<string>();
                operations[operationId == null ? method : $"{method}({operationId})"] =
                    NormalizeOperation(document, operation);
            }

            paths[path] = operations;
        }

        return new JsonObject
        {
            ["openapi"] = version.StartsWith("3.1", StringComparison.Ordinal) ? "3.1" : version,
            ["paths"] = paths
        };
    }

    private static JsonObject NormalizeOperation(JsonNode document, JsonObject operation)
    {
        var parameters = new JsonObject();
        foreach (var parameter in (operation["parameters"]?.AsArray() ?? []).Select(p => Resolve(document, p!))
                     .OrderBy(p => $"{p["in"]}:{p["name"]}", StringComparer.Ordinal))
        {
            parameters[$"{parameter["in"]}:{parameter["name"]}"] = new JsonObject
            {
                ["required"] = parameter["required"]?.GetValue<bool>() ?? false,
                ["schema"] = NormalizeSchema(document, parameter["schema"])
            };
        }

        var responses = new JsonObject();
        foreach (var (status, response) in Sorted(operation["responses"]))
            responses[status] = NormalizeResponse(document, status, Resolve(document, response!));

        return new JsonObject
        {
            ["operationId"] = operation["operationId"]?.DeepClone(),
            ["tags"] = operation["tags"]?.DeepClone(),
            ["x-eventcatalog-message-type"] = operation["x-eventcatalog-message-type"]?.DeepClone(),
            ["parameters"] = parameters,
            ["requestBody"] = FirstSchema(document, operation["requestBody"]) is { } requestBody
                ? NormalizeSchema(document, requestBody)
                : null,
            ["responses"] = responses
        };
    }

    private static JsonObject NormalizeResponse(JsonNode document, string status, JsonNode response)
    {
        var normalized = new JsonObject
        {
            ["headers"] = new JsonArray(Sorted(response["headers"]).Select(h => (JsonNode)h.Key).ToArray())
        };

        if (status == "304")
            return normalized;

        if (status.StartsWith('4') || status.StartsWith('5'))
        {
            var content = new JsonObject();
            foreach (var (mediaType, media) in Sorted(response["content"]))
                content[mediaType] = NormalizeProblemDetails(document, media?["schema"]);

            normalized["content"] = content;
            return normalized;
        }

        var body = FirstSchema(document, response) is { } schema ? NormalizeSchema(document, schema) : null;
        normalized["body"] = IsEmptyBodyPlaceholder(body) ? null : body;
        return normalized;
    }

    private static JsonNode? FirstSchema(JsonNode document, JsonNode? withContent) =>
        withContent == null
            ? null
            : Sorted(Resolve(document, withContent)["content"]).Select(c => c.Value?["schema"]).FirstOrDefault();

    private static bool IsEmptyBodyPlaceholder(JsonObject? body) =>
        body != null && body.Count == 1 && body["type"]?.GetValue<string>() == "object";

    private static JsonObject NormalizeProblemDetails(JsonNode document, JsonNode? schema)
    {
        var properties = schema == null ? null : Resolve(document, schema)["properties"];
        var members = new JsonObject();

        foreach (var member in ProblemDetailsMembers)
        {
            if (properties?[member] is { } property)
                members[member] = NormalizeType(Resolve(document, property)["type"]);
        }

        return new JsonObject { ["properties"] = members };
    }

    private static JsonObject NormalizeAsyncApi(JsonNode document)
    {
        var servers = new JsonObject();
        foreach (var (name, server) in Sorted(document["servers"]))
            servers[name] = server?["protocol"]?.DeepClone();

        var channels = new JsonObject();
        var messages = new SortedDictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (var (key, channel) in Sorted(document["channels"]))
        {
            var titles = new List<string>();
            foreach (var (_, reference) in Sorted(channel?["messages"]))
            {
                var message = Resolve(document, reference!);
                var title = message["title"]?.GetValue<string>() ?? "";
                titles.Add(title);
                messages[title] = NormalizeMessage(document, message);
            }

            channels[key] = new JsonObject
            {
                ["address"] = channel?["address"]?.DeepClone(),
                ["messages"] = Titles(titles)
            };
        }

        var operations = new JsonObject();
        foreach (var (id, operation) in Sorted(document["operations"]))
        {
            var channelReference = operation?["channel"]?["$ref"]?.GetValue<string>() ?? "";
            operations[id] = new JsonObject
            {
                ["action"] = operation?["action"]?.DeepClone(),
                ["channel"] = channelReference[(channelReference.LastIndexOf('/') + 1)..],
                ["messages"] = Titles((operation?["messages"]?.AsArray() ?? [])
                    .Select(m => Resolve(document, m!)["title"]?.GetValue<string>() ?? "")),
                ["bindings"] = BindingNames(operation)
            };
        }

        var messagesNode = new JsonObject();
        foreach (var (title, message) in messages)
            messagesNode[title] = message;

        return new JsonObject
        {
            ["asyncapi"] = document["asyncapi"]?.DeepClone(),
            ["info"] = new JsonObject
            {
                ["title"] = document["info"]?["title"]?.DeepClone(),
                ["version"] = document["info"]?["version"]?.DeepClone()
            },
            ["defaultContentType"] = document["defaultContentType"]?.DeepClone(),
            ["servers"] = servers,
            ["channels"] = channels,
            ["operations"] = operations,
            ["messages"] = messagesNode
        };
    }

    private static JsonObject NormalizeMessage(JsonNode document, JsonNode message)
    {
        var payload = message["payload"] is { } wrapped && wrapped["schemaFormat"] != null
            ? wrapped["schema"]
            : message["payload"];

        return new JsonObject
        {
            ["x-eventcatalog-message-type"] = message["x-eventcatalog-message-type"]?.DeepClone(),
            ["bindings"] = BindingNames(message),
            ["payload"] = NormalizeSchema(document, payload)
        };
    }

    private static JsonArray BindingNames(JsonNode? node) =>
        new(Sorted(node?["bindings"]).Select(b => (JsonNode)b.Key).ToArray());

    private static JsonArray Titles(IEnumerable<string> titles) =>
        new(titles.Distinct().Order(StringComparer.Ordinal).Select(t => (JsonNode)t).ToArray());

    private static JsonObject? NormalizeSchema(JsonNode document, JsonNode? schema)
    {
        if (schema == null)
            return null;

        var resolved = Resolve(document, schema);
        var normalized = new JsonObject();

        if (NormalizeType(resolved["type"]) is { } type)
            normalized["type"] = type;
        if (resolved["format"] is { } format)
            normalized["format"] = format.DeepClone();
        if (resolved["properties"] is JsonObject properties)
        {
            var normalizedProperties = new JsonObject();
            foreach (var (name, property) in Sorted(properties))
                normalizedProperties[name] = NormalizeSchema(document, property);
            normalized["properties"] = normalizedProperties;
        }

        if (resolved["items"] is { } items)
            normalized["items"] = NormalizeSchema(document, items);
        if (resolved["enum"] is JsonArray values)
            normalized["enum"] = values.DeepClone();
        else if (resolved["const"] is { } constant)
            normalized["enum"] = new JsonArray(constant.DeepClone());

        return normalized;
    }

    private static JsonNode? NormalizeType(JsonNode? type)
    {
        if (type is not JsonArray types)
            return type?.DeepClone();

        var withoutNull = types.Select(t => t!.GetValue<string>()).Where(t => t != "null").ToArray();
        return withoutNull.Length == 1
            ? withoutNull[0]
            : new JsonArray(withoutNull.Order(StringComparer.Ordinal).Select(t => (JsonNode)t).ToArray());
    }

    private static JsonNode Resolve(JsonNode document, JsonNode node)
    {
        while (node["$ref"]?.GetValue<string>() is { } reference)
        {
            var target = document;
            foreach (var segment in reference.TrimStart('#', '/').Split('/'))
                target = target[segment.Replace("~1", "/").Replace("~0", "~")]
                         ?? throw new ShouldAssertException($"Reference {reference} does not resolve");
            node = target;
        }

        return node;
    }

    private static IEnumerable<KeyValuePair<string, JsonNode?>> Sorted(JsonNode? node) =>
        node is JsonObject obj ? obj.OrderBy(p => p.Key, StringComparer.Ordinal) : [];

    private static void ShouldBeEqual(JsonNode? actual, JsonNode? expected, string path)
    {
        if (actual is JsonObject actualObject && expected is JsonObject expectedObject)
        {
            foreach (var (key, expectedValue) in expectedObject)
            {
                if (!actualObject.ContainsKey(key) && expectedValue != null)
                    throw Difference($"{path}['{key}']", "is missing", expectedValue, null);
                ShouldBeEqual(actualObject[key], expectedValue, $"{path}['{key}']");
            }

            foreach (var (key, actualValue) in actualObject)
            {
                if (!expectedObject.ContainsKey(key) && actualValue != null)
                    throw Difference($"{path}['{key}']", "is not expected", null, actualValue);
            }

            return;
        }

        if (!JsonNode.DeepEquals(actual, expected))
            throw Difference(path, "differs", expected, actual);
    }

    private static ShouldAssertException Difference(string path, string what, JsonNode? expected, JsonNode? actual) =>
        new($"Documents differ at {path}: it {what}.{Environment.NewLine}" +
            $"Expected: {expected?.ToJsonString() ?? "nothing"}{Environment.NewLine}" +
            $"Actual: {actual?.ToJsonString() ?? "nothing"}");
}
