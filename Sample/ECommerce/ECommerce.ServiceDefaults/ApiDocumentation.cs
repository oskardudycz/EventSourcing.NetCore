using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Bielu.AspNetCore.AsyncApi.Extensions;
using Core.Messaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace ECommerce.ServiceDefaults;

public record ResponseHeader(int StatusCode, string Name, string Description);

public static class ApiDocumentation
{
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
            options.AddSerializedDocumentTransformer((json, _, _) =>
                ValueTask.FromResult(WithECommerceConventions(json, description, events, channelDescriptions ?? []))));

    public static IEndpointConventionBuilder MapECommerceApiReference(
        this IEndpointRouteBuilder app,
        string? openApiDocument,
        string? asyncApiDocument
    ) =>
        app.MapScalarApiReference(options =>
        {
            if (openApiDocument != null)
                options.AddDocument(openApiDocument, openApiDocument, $"openapi/{openApiDocument}.json");
            if (asyncApiDocument != null)
                options.AddAsyncApiDocument(asyncApiDocument, asyncApiDocument, $"asyncapi/{asyncApiDocument}.json");
        });

    private static string WithECommerceConventions(
        string json,
        string description,
        string[] events,
        Dictionary<string, string> channelDescriptions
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

        return document.ToJsonString();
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
