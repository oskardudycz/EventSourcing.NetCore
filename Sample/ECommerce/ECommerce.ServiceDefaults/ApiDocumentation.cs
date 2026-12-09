using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Bielu.AspNetCore.AsyncApi.Attributes;
using Bielu.AspNetCore.AsyncApi.Extensions;
using Bielu.AspNetCore.AsyncApi.Services;
using Core.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace ECommerce.ServiceDefaults;

public record ResponseHeader(int StatusCode, string Name, string Description);

public record PublishedMessage(string Type, JsonElement Payload);

public static class ApiDocumentation
{
    private const string SourceRepository = "https://github.com/oskardudycz/EventSourcing.NetCore/blob/main/";
    private const string SampleDirectory = "Sample/ECommerce/";

    public static IServiceCollection AddECommerceOpenApi(
        this IServiceCollection services,
        string documentName,
        string tag,
        string tagDescription
    ) =>
        services
            .ConfigureHttpJsonOptions(options =>
            {
                options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
                options.SerializerOptions.Converters.Add(new UtcInstantJsonConverter());
            })
            .Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(options =>
                options.JsonSerializerOptions.Converters.Add(new UtcInstantJsonConverter()))
            .AddOpenApi(documentName, options =>
            {
                options.ShouldInclude = description => description.GroupName == documentName;
                options.AddDocumentTransformer((document, _, _) =>
                {
                    document.Info.Title = "E-Commerce";
                    document.Info.Version = "1.0.0";
                    document.Tags = new HashSet<OpenApiTag> { new() { Name = tag, Description = tagDescription } };
                    if (document.Paths.GetValueOrDefault("/messages") is OpenApiPathItem messages)
                        messages.Servers = [new OpenApiServer { Url = "..", Description = "The app that serves this document" }];
                    return Task.CompletedTask;
                });
                options.AddSchemaTransformer((schema, context, _) =>
                {
                    if (context.JsonTypeInfo.Type == typeof(DateTimeOffset))
                    {
                        schema.Type = JsonSchemaType.String;
                        schema.Format = "date-time";
                    }
                    if (schema.Type == null && schema.Enum is { Count: > 0 } values &&
                        values.All(value => value?.GetValueKind() == JsonValueKind.String))
                        schema.Type = JsonSchemaType.String;
                    return Task.CompletedTask;
                });
                options.AddOperationTransformer((operation, context, _) =>
                {
                    operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                    operation.Extensions["x-eventcatalog-message-type"] = new JsonNodeExtension(
                        context.Description.HttpMethod == "GET" ? "query" : "command");

                    foreach (var header in context.Description.ActionDescriptor.EndpointMetadata.OfType<ResponseHeader>())
                    {
                        var response = (OpenApiResponse)operation.Responses![header.StatusCode.ToString()];
                        response.Headers ??= new Dictionary<string, IOpenApiHeader>();
                        response.Headers[header.Name] = new OpenApiHeader
                        {
                            Description = header.Description,
                            Schema = new OpenApiSchema { Type = JsonSchemaType.String }
                        };
                    }

                    return Task.CompletedTask;
                });
            });

    public static IServiceCollection AddECommerceAsyncApi(
        this IServiceCollection services,
        string documentName,
        string description,
        string[] events,
        Dictionary<string, string>? channelDescriptions = null
    ) =>
        services.AddAsyncApi(documentName, options =>
        {
            options.CreateSchemaReferenceId = typeInfo =>
                typeInfo.Type.IsGenericType || AsyncApiOptions.CreateDefaultSchemaReferenceId(typeInfo) is null
                    ? AsyncApiOptions.CreateDefaultSchemaReferenceId(typeInfo)
                    : SchemaReferenceIdOf(typeInfo.Type);
            options.AddSerializedDocumentTransformer((json, context, _) =>
                ValueTask.FromResult(WithECommerceConventions(
                    json,
                    description,
                    events,
                    channelDescriptions ?? [],
                    MessageTypesOf(documentName),
                    context.ApplicationServices.GetRequiredService<MessageTypeMapper>())));
        });

    public static IEndpointConventionBuilder MapECommerceApiReference(
        this IEndpointRouteBuilder app,
        string? openApiDocument,
        string? asyncApiDocument
    ) =>
        app.MapScalarApiReference(options =>
        {
            if (openApiDocument != null)
                options.AddDocument(openApiDocument, $"{openApiDocument}: web API", $"openapi/{openApiDocument}.json");
            if (asyncApiDocument != null)
                options.AddAsyncApiDocument(asyncApiDocument, $"{asyncApiDocument}: messages", $"asyncapi/{asyncApiDocument}.json");
        });

    public static RouteHandlerBuilder MapMessagePublishing(this IEndpointRouteBuilder app, string documentName) =>
        app.MapPost("/messages", async (
                PublishedMessage message,
                [FromHeader(Name = MessageContext.CorrelationId)] string? correlationId,
                [FromHeader(Name = MessageContext.CausationId)] string? causationId,
                [FromHeader(Name = MessageContext.CustomerId)] string? customerId,
                MessageTypeMapper typeMapper,
                IMessageBus bus,
                CancellationToken ct) =>
            {
                if (typeMapper.ToType(message.Type) is not { } type)
                    return Results.Problem($"The bus doesn't know the message type '{message.Type}'",
                        statusCode: StatusCodes.Status400BadRequest);

                object payload;
                try
                {
                    payload = message.Payload.Deserialize(type, PublishingJsonOptions)!;
                }
                catch (JsonException exception)
                {
                    return Results.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
                }

                using (IdsFrom(correlationId, causationId, customerId))
                    await bus.Publish([payload], ct);

                return Results.Ok();
            })
            .WithGroupName(documentName)
            .WithSummary("Publish a message on the bus")
            .WithDescription(
                "Publishes a message as if a module sent it. The type is the message type name from the messages document; the payload is the message as JSON. The optional headers set the ids that the message and the messages it causes carry.")
            .ProducesProblem(StatusCodes.Status400BadRequest);

    private static readonly JsonSerializerOptions PublishingJsonOptions =
        new(MessageSerializer.JsonOptions)
        {
            RespectNullableAnnotations = true,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver
            {
                Modifiers =
                {
                    typeInfo =>
                    {
                        foreach (var property in typeInfo.Properties)
                            property.IsRequired = !property.IsSetNullable;
                    }
                }
            }
        };

    private static IDisposable? IdsFrom(string? correlationId, string? causationId, string? customerId)
    {
        if (string.IsNullOrWhiteSpace(correlationId))
            return string.IsNullOrWhiteSpace(customerId) ? null : MessageContext.ForCustomer(customerId);

        return MessageContext.Publishing(
            correlationId,
            string.IsNullOrWhiteSpace(causationId) ? correlationId : causationId,
            string.IsNullOrWhiteSpace(customerId) ? null : customerId);
    }

    private static string WithECommerceConventions(
        string json,
        string description,
        string[] events,
        Dictionary<string, string> channelDescriptions,
        Dictionary<string, Type> messageTypes,
        MessageTypeMapper typeMapper
    )
    {
        var document = JsonNode.Parse(json)!.AsObject();

        document["asyncapi"] = "3.1.0";
        document["info"] = new JsonObject { ["title"] = "E-commerce", ["version"] = "1.0.0", ["description"] = description };
        document["defaultContentType"] = "application/json";
        document["servers"] = new JsonObject
        {
            ["in-memory"] = new JsonObject { ["host"] = "localhost", ["protocol"] = "in-memory" },
            ["kafka"] = new JsonObject { ["host"] = "localhost:9092", ["protocol"] = "kafka" },
            ["rabbitmq"] = new JsonObject { ["host"] = "localhost:5672", ["protocol"] = "amqp" }
        };

        foreach (var (_, channel) in document["channels"]?.AsObject() ?? [])
        {
            var address = channel!["address"]?.GetValue<string>() ?? "";
            if (channelDescriptions.TryGetValue(address, out var channelDescription))
                channel["description"] = channelDescription;
        }

        foreach (var (_, operation) in document["operations"]?.AsObject() ?? [])
            operation!["bindings"] = InMemoryBinding();

        foreach (var (_, message) in document["components"]?["messages"]?.AsObject() ?? [])
        {
            message!["bindings"] = InMemoryBinding();
            message["x-eventcatalog-message-type"] =
                events.Contains(message["title"]?.GetValue<string>()) ? "event" : "command";
        }

        foreach (var (_, schema) in document["components"]?["schemas"]?.AsObject() ?? [])
            TypeStringEnums(schema);

        NameMessagesAsOnTheBus(document, messageTypes, typeMapper);

        return document.ToJsonString();
    }

    private static Dictionary<string, Type> MessageTypesOf(string documentName) =>
        AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => assembly.GetReferencedAssemblies()
                .Any(reference => reference.Name == typeof(AsyncApiAttribute).Assembly.GetName().Name))
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.GetCustomAttribute<AsyncApiAttribute>()?.DocumentName == documentName)
            .SelectMany(type => type.GetMethods())
            .SelectMany(method => method.GetCustomAttributes<MessageAttribute>())
            .Select(message => message.PayloadType)
            .OfType<Type>()
            .Distinct()
            .ToDictionary(type => JsonNamingPolicy.CamelCase.ConvertName(SchemaReferenceIdOf(type)));

    private static string SchemaReferenceIdOf(Type type) => type.FullName!.Replace('+', '.');

    private static void NameMessagesAsOnTheBus(
        JsonObject document,
        Dictionary<string, Type> messageTypes,
        MessageTypeMapper typeMapper
    )
    {
        var messages = document["components"]?["messages"]?.AsObject() ?? [];
        var busNames = messages.ToDictionary(message => message.Key, message => typeMapper.ToName(messageTypes[message.Key]));
        var names = busNames.ToDictionary(name => name.Key, name => name.Value.Replace(':', '.'));

        foreach (var (key, message) in messages.ToList())
        {
            var type = messageTypes[key];
            messages.Remove(key);
            message!["name"] = busNames[key];
            if (SourceUrlOf(type) is { } url)
                message!["externalDocs"] = new JsonObject { ["description"] = type.FullName, ["url"] = url };
            messages[names[key]] = message;
        }

        foreach (var (_, channel) in document["channels"]?.AsObject() ?? [])
        {
            if (channel?["messages"] is not JsonObject channelMessages)
                continue;

            channel["messages"] = new JsonObject(channelMessages.Select(message =>
                KeyValuePair.Create<string, JsonNode?>(
                    names[message.Key],
                    new JsonObject { ["$ref"] = $"#/components/messages/{names[message.Key]}" })));
        }

        foreach (var (_, operation) in document["operations"]?.AsObject() ?? [])
        {
            foreach (var reference in operation?["messages"]?.AsArray() ?? [])
            {
                var target = reference!["$ref"]!.GetValue<string>();
                var channelPath = target[..(target.LastIndexOf('/') + 1)];
                reference["$ref"] = channelPath + names[target[channelPath.Length..]];
            }
        }
    }

    private static string? SourceUrlOf(Type type)
    {
        var pdb = Path.ChangeExtension(type.Assembly.Location, ".pdb");
        if (!File.Exists(pdb))
            return null;

        using var provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(pdb));
        var reader = provider.GetMetadataReader();

        var file = type
            .GetMembers(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic |
                        BindingFlags.Instance | BindingFlags.Static)
            .OfType<MethodBase>()
            .SelectMany(method => reader
                .GetMethodDebugInformation(MetadataTokens.MethodDefinitionHandle(method.MetadataToken))
                .GetSequencePoints())
            .Select(point => reader.GetString(reader.GetDocument(point.Document).Name).Replace('\\', '/'))
            .FirstOrDefault(path => path.Contains(SampleDirectory, StringComparison.Ordinal));

        return file == null ? null : SourceRepository + file[file.IndexOf(SampleDirectory, StringComparison.Ordinal)..];
    }

    private static void TypeStringEnums(JsonNode? schema)
    {
        if (schema is not JsonObject schemaObject)
            return;

        if (schemaObject["enum"] is JsonArray values && schemaObject["type"] == null &&
            values.All(value => value?.GetValueKind() == JsonValueKind.String))
            schemaObject["type"] = "string";

        foreach (var (_, property) in schemaObject["properties"]?.AsObject() ?? [])
            TypeStringEnums(property);

        TypeStringEnums(schemaObject["items"]);
    }

    private static JsonObject InMemoryBinding() => new() { ["x-in-memory"] = new JsonObject() };
}
