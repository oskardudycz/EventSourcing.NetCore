using System.Text.Json.Nodes;
using Xunit;
using static System.Net.HttpStatusCode;
using static ECommerce.Tests.Documents.DocumentComparison;
using static Ogooreck.API.ApiSpecification;

namespace ECommerce.Tests.Documents;

public class JvmDocumentsComparisonTests(ECommerceApps apps)
{
    private readonly CartsApi carts = apps.Carts;
    private readonly OrdersApi orders = apps.Orders;
    private readonly PaymentsApi payments = apps.Payments;
    private readonly ShipmentsApi shipments = apps.Shipments;

    [Fact]
    public Task PaymentsAsyncApiDocumentMatchesTheJvmDocument() =>
        payments.Given()
            .When(Get("/asyncapi/payments.json"))
            .Then([
                ExpectResponse(OK, Body<JsonNode>(document =>
                    AsyncApiShouldMatch(document, JvmDocuments.Read("asyncapi-payments.json"))))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task ShipmentsAsyncApiDocumentMatchesTheJvmDocument() =>
        shipments.Given()
            .When(Get("/asyncapi/shipments.json"))
            .Then([
                ExpectResponse(OK, Body<JsonNode>(document =>
                    AsyncApiShouldMatch(document, JvmDocuments.Read("asyncapi-shipments.json"))))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task ShoppingCartsOpenApiDocumentMatchesTheJvmDocument() =>
        carts.Given()
            .When(Get("/openapi/shopping_carts.json"))
            .Then([
                ExpectResponse(OK, Body<JsonNode>(document =>
                    OpenApiShouldMatch(WithoutPublishingMessages(document), JvmDocuments.Read("openapi-shopping_carts.json"))))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task ShoppingCartsAsyncApiDocumentMatchesTheJvmDocument() =>
        carts.Given()
            .When(Get("/asyncapi/shopping_carts.json"))
            .Then([
                ExpectResponse(OK, Body<JsonNode>(document =>
                    AsyncApiShouldMatch(document, JvmDocuments.Read("asyncapi-shopping_carts.json"))))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task OrdersOpenApiDocumentMatchesTheJvmDocument() =>
        orders.Given()
            .When(Get("/openapi/orders.json"))
            .Then([
                ExpectResponse(OK, Body<JsonNode>(document =>
                    OpenApiShouldMatch(WithoutPublishingMessages(document), WithTheDotNetOrdersDifferences(JvmDocuments.Read("openapi-orders.json")))))
            ], TestContext.Current.CancellationToken);

    [Fact]
    public Task OrdersAsyncApiDocumentMatchesTheJvmDocument() =>
        orders.Given()
            .When(Get("/asyncapi/orders.json"))
            .Then([
                ExpectResponse(OK, Body<JsonNode>(document =>
                    AsyncApiShouldMatch(document, JvmDocuments.Read("asyncapi-orders.json"))))
            ], TestContext.Current.CancellationToken);

    private static JsonNode WithoutPublishingMessages(JsonNode document)
    {
        document["paths"]!.AsObject().Remove("/messages");
        return document;
    }

    private static JsonNode WithTheDotNetOrdersDifferences(JsonNode jvmDocument)
    {
        var paths = jvmDocument["paths"]!;

        var checkoutSession = paths["/customers/{customerId}/orders/{orderId}/payments/{paymentId}/checkout-session"]!
            ["post"]!["responses"]!.AsObject();
        checkoutSession.Remove("200");
        checkoutSession["303"] = new JsonObject { ["description"] = "See Other" };

        return jvmDocument;
    }
}
