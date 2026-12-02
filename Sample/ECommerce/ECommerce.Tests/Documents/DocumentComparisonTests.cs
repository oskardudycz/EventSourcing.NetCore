using System.Text.Json.Nodes;
using Shouldly;
using Xunit;
using static ECommerce.Tests.Documents.DocumentComparison;

namespace ECommerce.Tests.Documents;

public class DocumentComparisonTests
{
    private const string OrderStatusPath = "/customers/{customerId}/orders/{orderId}";

    [Fact]
    public void ComparingAnOrderStatusWithoutTrackingNumberNamesThePathTheOperationAndTheField()
    {
        var expected = JvmDocuments.Read("openapi-orders.json");
        var actual = JvmDocuments.Read("openapi-orders.json");
        actual["components"]!["schemas"]!["OrderStatus"]!["properties"]!.AsObject().Remove("trackingNumber");

        var failure = Should.Throw<ShouldAssertException>(() => OpenApiShouldMatch(actual, expected));

        failure.Message.ShouldContain(OrderStatusPath);
        failure.Message.ShouldContain("get");
        failure.Message.ShouldContain("trackingNumber");
    }

    [Fact]
    public void ComparingPaymentsWithoutTimeOutPaymentNamesTheChannelAndTheMessage()
    {
        const string timeOutPayment = "io.eventdriven.ecommerce.payments.PaymentCommand.TimeOutPayment";
        var expected = JvmDocuments.Read("asyncapi-payments.json");
        var actual = JvmDocuments.Read("asyncapi-payments.json");
        actual["channels"]!["payments-internal"]!["messages"]!.AsObject().Remove(timeOutPayment);
        actual["operations"]!.AsObject().Remove("payments-internal_receive_timeOutPayment");
        actual["components"]!["messages"]!.AsObject().Remove(timeOutPayment);

        var failure = Should.Throw<ShouldAssertException>(() => AsyncApiShouldMatch(actual, expected));

        failure.Message.ShouldContain("payments-internal");
        failure.Message.ShouldContain("TimeOutPayment");
    }

    [Theory]
    [InlineData("openapi-shopping_carts.json")]
    [InlineData("openapi-orders.json")]
    [InlineData("asyncapi-shopping_carts.json")]
    [InlineData("asyncapi-orders.json")]
    [InlineData("asyncapi-payments.json")]
    [InlineData("asyncapi-shipments.json")]
    public void EachJvmDocumentEqualsItself(string fileName)
    {
        var expected = JvmDocuments.Read(fileName);
        var actual = JvmDocuments.Read(fileName);

        if (fileName.StartsWith("openapi", StringComparison.Ordinal))
            OpenApiShouldMatch(actual, expected);
        else
            AsyncApiShouldMatch(actual, expected);
    }

    [Fact]
    public void ComponentNamesAndUnusedComponentsDoNotMatter()
    {
        var expected = JvmDocuments.Read("openapi-shopping_carts.json");
        var actual = JvmDocuments.Read("openapi-shopping_carts.json");
        var schemas = actual["components"]!["schemas"]!.AsObject();
        var problemDetails = schemas["ProblemDetail"]!;
        schemas.Remove("ProblemDetail");
        schemas["ProblemDetails"] = problemDetails;
        schemas["Unused"] = new JsonObject { ["type"] = "string" };
        actual = JsonNode.Parse(
            actual.ToJsonString().Replace("#/components/schemas/ProblemDetail\"", "#/components/schemas/ProblemDetails\"",
                StringComparison.Ordinal))!;

        OpenApiShouldMatch(actual, expected);
    }

    [Fact]
    public void DroppedFieldsDoNotMatter()
    {
        var expectedOpenApi = JvmDocuments.Read("openapi-shopping_carts.json");
        var actualOpenApi = JvmDocuments.Read("openapi-shopping_carts.json");
        var cart = actualOpenApi["paths"]!["/customers/{customerId}/shopping-carts/current"]!["get"]!;
        cart["summary"] = "Another summary";
        cart["description"] = "Another description";
        cart["responses"]!["200"]!["description"] = "Another response description";
        cart["responses"]!["200"]!["headers"]!["ETag"]!.AsObject().Remove("style");
        actualOpenApi["components"]!["schemas"]!["Cart"]!["title"] = "Another title";
        actualOpenApi["components"]!["schemas"]!["Cart"]!["examples"] = new JsonArray("example");
        actualOpenApi["x-generator"] = "another generator";
        actualOpenApi.AsObject().Remove("servers");

        OpenApiShouldMatch(actualOpenApi, expectedOpenApi);

        var expectedAsyncApi = JvmDocuments.Read("asyncapi-payments.json");
        var actualAsyncApi = JvmDocuments.Read("asyncapi-payments.json");
        actualAsyncApi["id"] = "urn:payments";
        actualAsyncApi["servers"]!["kafka"]!["host"] = "another:9092";
        actualAsyncApi["servers"]!["kafka"]!["description"] = "Another description";
        var authorizePayment =
            actualAsyncApi["components"]!["messages"]!["io.eventdriven.ecommerce.payments.PaymentCommand.AuthorizePayment"]!;
        authorizePayment["name"] = "authorizePayment";
        authorizePayment["description"] = "Another description";
        authorizePayment.AsObject().Remove("headers");
        actualAsyncApi["operations"]!["payments-requests_receive_authorizePayment"]!["title"] = "Another title";

        AsyncApiShouldMatch(actualAsyncApi, expectedAsyncApi);
    }

    [Fact]
    public void OpenApiVersionsAreComparedByTheir31Prefix()
    {
        OpenApiShouldMatch(OpenApi("3.1.1"), OpenApi("3.1.0"));

        var failure = Should.Throw<ShouldAssertException>(() => OpenApiShouldMatch(OpenApi("3.0.1"), OpenApi("3.1.0")));

        failure.Message.ShouldContain("openapi");
    }

    [Fact]
    public void NullInATypeArrayIsIgnored() =>
        OpenApiShouldMatch(
            OpenApiWithResponse("200", Body(Schema("""{ "type": ["string", "null"] }"""))),
            OpenApiWithResponse("200", Body(Schema("""{ "type": "string" }"""))));

    [Fact]
    public void SchemaRequiredArraysAreIgnored() =>
        OpenApiShouldMatch(
            OpenApiWithResponse("200",
                Body(Schema("""{ "type": "object", "required": ["name"], "properties": { "name": { "type": "string" } } }"""))),
            OpenApiWithResponse("200",
                Body(Schema("""{ "type": "object", "properties": { "name": { "type": "string" } } }"""))));

    [Fact]
    public void AConstEqualsASingleValueEnum()
    {
        OpenApiShouldMatch(
            OpenApiWithResponse("200", Body(Schema("""{ "type": "string", "const": "x" }"""))),
            OpenApiWithResponse("200", Body(Schema("""{ "type": "string", "enum": ["x"] }"""))));

        Should.Throw<ShouldAssertException>(() => OpenApiShouldMatch(
            OpenApiWithResponse("200", Body(Schema("""{ "type": "string", "const": "x" }"""))),
            OpenApiWithResponse("200", Body(Schema("""{ "type": "string", "enum": ["y"] }""")))));
    }

    [Fact]
    public void ProblemDetailsAreComparedOnTheStandardMembersOnly()
    {
        var expected = OpenApiWithResponse("404", Problem(ProblemDetailsSchema()));
        var withExtraMemberAndFormat = ProblemDetailsSchema();
        withExtraMemberAndFormat["properties"]!["properties"] = new JsonObject { ["type"] = "object" };
        withExtraMemberAndFormat["properties"]!["status"]!["format"] = "int64";

        OpenApiShouldMatch(OpenApiWithResponse("404", Problem(withExtraMemberAndFormat)), expected);

        var withoutDetail = ProblemDetailsSchema();
        withoutDetail["properties"]!.AsObject().Remove("detail");

        var failure = Should.Throw<ShouldAssertException>(() =>
            OpenApiShouldMatch(OpenApiWithResponse("404", Problem(withoutDetail)), expected));

        failure.Message.ShouldContain("detail");
    }

    [Fact]
    public void TheSpringdocEmptyBodyPlaceholderIsDropped() =>
        OpenApiShouldMatch(
            OpenApiWithResponse("202", new JsonObject()),
            OpenApiWithResponse("202", Body(Schema("""{ "type": "object" }"""), "*/*")));

    [Fact]
    public void NotModifiedIsComparedByStatusAndHeadersOnly()
    {
        OpenApiShouldMatch(
            OpenApiWithResponse("304", WithETag(new JsonObject())),
            OpenApiWithResponse("304", WithETag(Body(Schema("""{ "type": "string" }""")))));

        Should.Throw<ShouldAssertException>(() => OpenApiShouldMatch(
            OpenApiWithResponse("304", new JsonObject()),
            OpenApiWithResponse("304", WithETag(new JsonObject()))));
    }

    [Fact]
    public void SuccessMediaTypesAreNotCompared() =>
        OpenApiShouldMatch(
            OpenApiWithResponse("200", Body(Schema("""{ "type": "string" }"""), "application/json")),
            OpenApiWithResponse("200", Body(Schema("""{ "type": "string" }"""), "*/*")));

    [Fact]
    public void ThePayloadIsTakenFromInsideTheSchemaFormatWrapper()
    {
        var payload = Schema("""{ "type": "object", "properties": { "paymentId": { "type": "string" } } }""");

        AsyncApiShouldMatch(
            AsyncApiWithPayload(payload.DeepClone()),
            AsyncApiWithPayload(new JsonObject
            {
                ["schemaFormat"] = "application/vnd.aai.asyncapi+json;version=3.1.0",
                ["schema"] = payload.DeepClone()
            }));
    }

    [Fact]
    public void AChangedPropertyTypeFailsNamingTheProperty()
    {
        var failure = Should.Throw<ShouldAssertException>(() => OpenApiShouldMatch(
            OpenApiWithResponse("200",
                Body(Schema("""{ "type": "object", "properties": { "quantity": { "type": "string" } } }"""))),
            OpenApiWithResponse("200",
                Body(Schema("""{ "type": "object", "properties": { "quantity": { "type": "integer" } } }""")))));

        failure.Message.ShouldContain("quantity");
    }

    [Fact]
    public void AMissingPathOrOperationFails()
    {
        var expected = JvmDocuments.Read("openapi-shopping_carts.json");

        var withoutPath = JvmDocuments.Read("openapi-shopping_carts.json");
        withoutPath["paths"]!.AsObject().Remove("/customers/{customerId}/shopping-carts/current/checkout");

        Should.Throw<ShouldAssertException>(() => OpenApiShouldMatch(withoutPath, expected))
            .Message.ShouldContain("/customers/{customerId}/shopping-carts/current/checkout");

        var withoutMethod = JvmDocuments.Read("openapi-shopping_carts.json");
        withoutMethod["paths"]!["/customers/{customerId}/shopping-carts/current/product-items"]!.AsObject()
            .Remove("delete");

        Should.Throw<ShouldAssertException>(() => OpenApiShouldMatch(withoutMethod, expected))
            .Message.ShouldContain("delete");
    }

    private static JsonObject OpenApi(string version) =>
        new() { ["openapi"] = version, ["paths"] = new JsonObject() };

    private static JsonObject OpenApiWithResponse(string status, JsonObject response) =>
        new()
        {
            ["openapi"] = "3.1.0",
            ["paths"] = new JsonObject
            {
                ["/things"] = new JsonObject
                {
                    ["get"] = new JsonObject
                    {
                        ["operationId"] = "Things",
                        ["responses"] = new JsonObject { [status] = response }
                    }
                }
            }
        };

    private static JsonObject AsyncApiWithPayload(JsonNode payload) =>
        new()
        {
            ["asyncapi"] = "3.1.0",
            ["channels"] = new JsonObject
            {
                ["things"] = new JsonObject
                {
                    ["address"] = "things",
                    ["messages"] = new JsonObject
                    {
                        ["Thing"] = new JsonObject { ["$ref"] = "#/components/messages/Thing" }
                    }
                }
            },
            ["operations"] = new JsonObject(),
            ["components"] = new JsonObject
            {
                ["messages"] = new JsonObject
                {
                    ["Thing"] = new JsonObject { ["title"] = "Thing", ["payload"] = payload }
                }
            }
        };

    private static JsonObject Schema(string json) => JsonNode.Parse(json)!.AsObject();

    private static JsonObject Body(JsonObject schema, string mediaType = "application/json") =>
        new() { ["content"] = new JsonObject { [mediaType] = new JsonObject { ["schema"] = schema } } };

    private static JsonObject Problem(JsonObject schema) => Body(schema, "application/problem+json");

    private static JsonObject WithETag(JsonObject response)
    {
        response["headers"] = new JsonObject { ["ETag"] = new JsonObject { ["schema"] = Schema("""{ "type": "string" }""") } };
        return response;
    }

    private static JsonObject ProblemDetailsSchema() =>
        Schema(
            """
            {
              "type": "object",
              "properties": {
                "type": { "type": "string", "format": "uri" },
                "title": { "type": "string" },
                "status": { "type": "integer", "format": "int32" },
                "detail": { "type": "string" },
                "instance": { "type": "string", "format": "uri" }
              }
            }
            """);
}
